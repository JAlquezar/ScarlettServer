namespace ScarlettServer.Tests;

/// <summary>
/// The least of ESX and of QBCore that the phone needs, written for these tests: the names and the behaviour that others count on, with
/// invented people. Their real resources are not in this repository. They are tried in the bench: see InteropHost/FrameworkStory.cs.
/// The orders of the test: /has N, /character N K (0 is nobody), /wage N AMOUNT, /write N AMOUNT and /broken N: that one cannot receive.
/// </summary>
internal static class PretendFrameworks
{
    public static string IdOf(string place) => place == "esx" ? "es_extended" : "qb-core";

    public static string Script(string place) => place == "esx" ? Esx : Qb;

    /// <summary>Like ESX: accounts called money and bank, a yes or a no for each movement, and three events.</summary>
    private const string Esx = """
        local people, broken = {}, 0
        local function person(source, which)
            local self = { source = source, identifier = 'char' .. which .. ':' .. GetPlayerIdentifierByType(source, 'license'), accounts = { money = 5000, bank = 15000 } }
            local function change(name, by, event, why)
                if type(by) ~= 'number' or by ~= by then error('an invalid number') end
                if self.accounts[name] + by < 0 then return false end
                self.accounts[name] = self.accounts[name] + by
                TriggerEvent(event, source, name, math.abs(by), why)
                return true
            end
            function self.getName() return GetPlayerName(source) .. ' Prado' .. (which > 1 and ' the ' .. which .. 'nd' or '') end
            function self.getAccount(name) return { name = name, money = self.accounts[name] } end
            function self.addAccountMoney(name, by, why) if broken == source then error('it is broken') end return change(name, by, 'esx:addAccountMoney', why) end
            function self.removeAccountMoney(name, by, why) return change(name, -by, 'esx:removeAccountMoney', why) end
            function self.setAccountMoney(name, to, why) self.accounts[name] = to TriggerEvent('esx:setAccountMoney', source, name, to, why) end
            return self
        end
        local kept = {}
        local function choose(source, which)
            if which == 0 then people[source] = nil return end
            local key = GetPlayerIdentifierByType(source, 'license') .. which
            kept[key] = kept[key] or person(source, which)
            people[source] = kept[key]
            TriggerEvent('esx:playerLoaded', source, people[source], false)
        end
        local ESX = { GetPlayerFromId = function(source) return people[tonumber(source)] end }
        exports('getSharedObject', function() return ESX end)
        AddEventHandler('playerJoining', function() choose(source, 1) end)
        AddEventHandler('playerDropped', function() people[source] = nil end)
        RegisterCommand('has', function(_, a) local p = people[tonumber(a[1])] print('HAS', a[1], p.accounts.money, p.accounts.bank) end)
        RegisterCommand('character', function(_, a) choose(tonumber(a[1]), tonumber(a[2])) end)
        RegisterCommand('wage', function(_, a) people[tonumber(a[1])].addAccountMoney('bank', tonumber(a[2]), 'Paycheck') end)
        RegisterCommand('write', function(_, a) people[tonumber(a[1])].setAccountMoney('bank', tonumber(a[2]), 'Fine') end)
        RegisterCommand('broken', function(_, a) broken = tonumber(a[1]) end)
        """;

    /// <summary>Like QBCore: what is asked for is a copy, the bank may go below zero, each character has its number, and one event for everything.</summary>
    private const string Qb = """
        local people, broken = {}, 0
        local function person(source, which)
            local license = GetPlayerIdentifierByType(source, 'license')
            local self = { Functions = {}, PlayerData = { source = source, license = license, citizenid = 'QB' .. which .. license:sub(-8), money = { cash = 5000, bank = 15000, crypto = 0 },
                charinfo = { firstname = GetPlayerName(source), lastname = 'Prado' .. (which > 1 and ' the ' .. which .. 'nd' or ''), phone = '5' .. which .. ('%08d'):format(source) } } }
            local money = self.PlayerData.money
            function self.Functions.AddMoney(name, by, why)
                if broken == source then return false end
                money[name] = money[name] + by
                TriggerEvent('QBCore:Server:OnMoneyChange', source, name, by, 'add', why)
                return true
            end
            function self.Functions.RemoveMoney(name, by, why)
                if name == 'cash' and money.cash < by then return false end
                if money[name] - by < -5000 then return false end
                money[name] = money[name] - by
                TriggerEvent('QBCore:Server:OnMoneyChange', source, name, by, 'remove', why)
                return true
            end
            function self.Functions.SetMoney(name, to, why) money[name] = to TriggerEvent('QBCore:Server:OnMoneyChange', source, name, to, 'set', why) return true end
            return self
        end
        local kept = {}
        local function choose(source, which)
            if which == 0 then people[source] = nil TriggerEvent('QBCore:Server:OnPlayerUnload', source) return end
            local key = GetPlayerIdentifierByType(source, 'license') .. which
            kept[key] = kept[key] or person(source, which)
            people[source] = kept[key]
            TriggerEvent('QBCore:Server:PlayerLoaded', people[source])
        end
        local QBCore = { Functions = { GetPlayer = function(source) return people[tonumber(source)] end } }
        exports('GetCoreObject', function() return QBCore end)
        AddEventHandler('playerJoining', function() choose(source, 1) end)
        AddEventHandler('playerDropped', function() people[source] = nil end)
        RegisterCommand('has', function(_, a) local m = people[tonumber(a[1])].PlayerData.money print('HAS', a[1], m.cash, m.bank) end)
        RegisterCommand('character', function(_, a) choose(tonumber(a[1]), tonumber(a[2])) end)
        RegisterCommand('wage', function(_, a) people[tonumber(a[1])].Functions.AddMoney('bank', tonumber(a[2]), 'Paycheck') end)
        RegisterCommand('write', function(_, a) people[tonumber(a[1])].Functions.SetMoney('bank', tonumber(a[2]), 'Fine') end)
        RegisterCommand('broken', function(_, a) broken = tonumber(a[1]) end)
        """;
}
