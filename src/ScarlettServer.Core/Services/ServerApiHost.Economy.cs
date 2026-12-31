using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed record ShopCatalogEntry(
    string Id,
    string Name,
    string Category,
    long Price,
    bool IsVehicle);

internal sealed record EconomyBuyInput(string? SessionToken, string? ItemId);
internal sealed record EconomyBankInput(string? SessionToken, string? Action, long Amount);
internal sealed record LiveProgressInput(string? SessionToken, long? Cash, int Health, double X, double Y, double Z);

public sealed partial class ServerApiHost
{
    public static IReadOnlyList<ShopCatalogEntry> ShopCatalog => ScarlettCoreEconomyService.BuiltInDefaultCatalog;

    private async Task<bool> HandleEconomyRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        bool isEconomyEndpoint = (method == "GET" && path == "/api/economy/catalog")
            || (method == "POST" && path == "/api/economy/buy")
            || (method == "POST" && path == "/api/economy/bank");

        if (isEconomyEndpoint && !Resources.IsRunning(ScarlettCoreEconomyService.ResourceId))
        {
            await WriteJsonAsync(ctx.Response, 503, new
            {
                ok = false,
                code = "resource_stopped",
                resource = ScarlettCoreEconomyService.ResourceId,
                message = $"Resource '{ScarlettCoreEconomyService.ResourceId}' is stopped.",
            });
            return true;
        }

        if (method == "GET" && path == "/api/economy/catalog")
        {
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, resource = ScarlettCoreEconomyService.ResourceId, items = CoreEconomy.GetCatalog() });
            return true;
        }

        if (method == "POST" && path == "/api/economy/buy")
        {
            using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
            EconomyBuyInput? req = JsonSerializer.Deserialize<EconomyBuyInput>(await reader.ReadToEndAsync(), JsonOptions);
            if (!TryResolveSession(req?.SessionToken, ctx, out ActiveSession? session))
            {
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Invalid session token." });
                return true;
            }

            if (IsRoleplay)
            {
                // Weapons and cars from anywhere would leave the shops of the city without a reason.
                Commands.Enqueue(session.PlayerId, "announce", new Dictionary<string, string> { ["text"] = I18n.T("str.srv.shop_closed_rp") });
                await WriteJsonAsync(ctx.Response, 503, new { ok = false, code = "roleplay", message = I18n.T("str.srv.shop_closed_rp") });
                return true;
            }

            ShopCatalogEntry? entry = CoreEconomy.FindItem(req?.ItemId);
            if (entry is null)
            {
                await WriteJsonAsync(ctx.Response, 404, new { ok = false, code = "unknown_item", message = "Unknown shop item." });
                return true;
            }

            (bool ok, string code, bool alreadyOwned, PlayerRecord? rec) = Players.TryPurchase(
                session.PlayerId, entry.Id, entry.Name, entry.Price, entry.IsVehicle);

            if (ok && !alreadyOwned)
            {
                Logs.WriteAudit("scarlett-core", entry.IsVehicle ? "buy_vehicle" : "buy_item", session.PlayerId, $"{entry.Id}:${entry.Price}");
                EmitLog("INFO", "economy", $"{session.Username} -> {entry.Id} (${entry.Price:N0})");
            }
            StateChanged?.Invoke();

            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok,
                code,
                alreadyOwned,
                itemId = entry.Id,
                isVehicle = entry.IsVehicle,
                cash = rec?.Stats.Money ?? 0,
                bank = rec?.Stats.Bank ?? 0,
                ownedVehicles = rec?.Stats.OwnedVehicles ?? [],
            });
            return true;
        }

        if (method == "POST" && path == "/api/economy/bank")
        {
            using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
            EconomyBankInput? req = JsonSerializer.Deserialize<EconomyBankInput>(await reader.ReadToEndAsync(), JsonOptions);
            if (!TryResolveSession(req?.SessionToken, ctx, out ActiveSession? session))
            {
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Invalid session token." });
                return true;
            }

            bool isDeposit = !string.Equals(req?.Action?.Trim(), "withdraw", StringComparison.OrdinalIgnoreCase);
            (bool ok, string code, PlayerRecord? rec) = Players.TransferBank(session.PlayerId, req?.Amount ?? 0, isDeposit);
            if (ok)
                Logs.WriteAudit("scarlett-core", isDeposit ? "bank_deposit" : "bank_withdraw", session.PlayerId, $"{req?.Amount ?? 0}");
            StateChanged?.Invoke();

            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok,
                code,
                cash = rec?.Stats.Money ?? 0,
                bank = rec?.Stats.Bank ?? 0,
            });
            return true;
        }

        if (method == "POST" && path == "/api/player/live")
        {
            using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
            LiveProgressInput? req = JsonSerializer.Deserialize<LiveProgressInput>(await reader.ReadToEndAsync(), JsonOptions);
            if (!TryResolveSession(req?.SessionToken, ctx, out ActiveSession? session))
            {
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Invalid session token." });
                return true;
            }

            session.LastSeenUtc = DateTimeOffset.UtcNow;
            PlayerRecord? rec = null;
            if (req is not null)
            {
                rec = Players.MergeLiveSync(session.PlayerId, req.Cash, req.Health, req.X, req.Y, req.Z);
                UdpRelay?.RememberPlace(session.PlayerId, req.X, req.Y, req.Z, reported: true);
            }
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                cash = rec?.Stats.Money ?? 0,
                bank = rec?.Stats.Bank ?? 0,
            });
            return true;
        }

        return false;
    }

    private bool TryResolveSession(string? tokenFromBody, HttpListenerContext ctx, out ActiveSession session)
    {
        string? token = !string.IsNullOrWhiteSpace(tokenFromBody)
            ? tokenFromBody
            : (ctx.Request.QueryString["token"] ?? ctx.Request.Headers["X-Session-Token"]);
        if (!string.IsNullOrWhiteSpace(token) && _sessions.TryGetValue(token, out ActiveSession? found))
        {
            session = found;
            return true;
        }
        session = default!;
        return false;
    }
}
