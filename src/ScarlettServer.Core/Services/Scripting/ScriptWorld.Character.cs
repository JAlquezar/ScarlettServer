using System.Globalization;

namespace ScarlettServer.Services.Scripting;

/// <summary>A place where a player is put, with the heading in degrees.</summary>
public readonly record struct StandPoint(double X, double Y, double Z, double Heading);

/// <summary>The character that the server keeps of each player. The game of that player puts it on when they enter; the resource "character" asks for it.</summary>
public sealed partial class ScriptWorld
{
    /// <summary>The console or the panel sends somebody to make their character again: (player).</summary>
    public const string CreatorEvent = "scarlett:creator", CreatorResource = "character";

    private void DefineCharacter()
    {
        // created, base ("jason", "lucia" or "ped"), model and pieces, or nothing when the server does not know this player.
        Define("ScarlettGetCharacter", (ResourceVm _, ref MpReader a) =>
        {
            if (PlayerAt(ref a) is not { } m || _s.CharacterOf(m.Id) is not { } has) return Nothing;
            MpWriter w = new MpWriter().Array(1).Map(4).Text("created").Bool(has.Completed).Text("base").Text(has.BaseType).Text("model").Text(has.ModelHash).Text("pieces").Array(has.Items.Count);
            foreach (string piece in has.Items) w.Int((long)Hex(piece));
            return w.ToArray();
        });
        // (player, base, model or nil, pieces). It is kept as the one that they have made.
        Define("ScarlettSaveCharacter", (ResourceVm vm, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            string kind = a.ReadString();
            if (kind is not ("jason" or "lucia" or "ped")) throw new ScriptCallException("the body is 'jason', 'lucia' or 'ped'");
            string model = a.NextIsNil ? "" : CharacterAppearance.NormalizeHex(a.ReadString());
            if (a.NextIsNil) a.ReadRaw();
            if (kind == "ped" && model.Length == 0) throw new ScriptCallException("a body of the street needs its model, such as '0x1F2E3D4C'");
            var pieces = new List<string>();
            if (!a.End && a.NextIsArray)
                for (int n = a.ReadArrayHeader(); n > 0; n--)
                    if (unchecked((uint)a.ReadInt()) is not 0 and uint piece && pieces.Count < MostPieces) pieces.Add($"0x{piece:X8}");
            return MpWriter.One(m is not null && _s.SaveCharacter(m.Id, new CharacterAppearance { BaseType = kind, ModelHash = kind == "ped" ? model : "", Items = pieces }, vm.Name));
        });
        // Whether whoever enters without a character has to make one, and where: the place of the creator, and the one where they come out.
        Define("ScarlettCreatorSettings", (ResourceVm _, ref MpReader _) =>
        {
            (bool asks, StandPoint making, StandPoint world) = _s.Creator();
            var w = new MpWriter().Array(3).Bool(asks);
            foreach (StandPoint p in new[] { making, world }) w.Array(4).Number(p.X).Number(p.Y).Number(p.Z).Number(p.Heading);
            return w.ToArray();
        });
    }

    private const int MostPieces = 32;
    private static ulong Hex(string text) => ulong.TryParse(text.AsSpan(text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? 2 : 0), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong n) ? n : 0;

    /// <summary>Tells the resource that somebody has to make their character.</summary>
    public void AskForCharacter(string playerId) => Post(() => { if (_members.Values.FirstOrDefault(m => m.Id == playerId) is { } m) Emit(CreatorEvent, MpWriter.One((long)m.Number)); });
}
