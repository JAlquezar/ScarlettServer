-- ES: El dinero, en la mano y en el banco
test('The money, in hand and in the bank', function(player)
    local cash, bank = GetPlayerMoney(player.number)
    equal(GivePlayerMoney(player.number, 100, 'a gift'), true)
    equal(TakePlayerMoney(player.number, 30, 'bread'), true)
    equal(TakePlayerMoney(player.number, 999999999, 'a palace'), false)  -- there is not enough, and nothing is taken
    equal(DepositPlayerMoney(player.number, 50, 'savings'), true)
    equal(WithdrawPlayerMoney(player.number, 10, 'savings'), true)
    equal(GivePlayerBankMoney(player.number, 5, 'interest'), true)
    equal({ GetPlayerMoney(player.number) }, { cash + 30, bank + 45 })
end)

-- ES: De un jugador a otro: entero o nada
test('From one player to another: whole or not at all', function(player)
    local leo = join('Leo')
    DepositPlayerMoney(player.number, 200, 'savings')
    equal(SendPlayerMoney(player.number, leo.number, 150, 'the rent'), true)
    equal(SendPlayerMoney(player.number, leo.number, 150, 'the rent'), false)
    equal(select(2, GetPlayerMoney(leo.number)), 150)
end)
