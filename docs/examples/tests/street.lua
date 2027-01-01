-- The cars and the people that the street has by itself. In this example nobody is playing, so there is none: see what each one answers.
-- ES: Parar el coche de la calle más cercano, bajar a quien lo conduce y dejar que siga
test('To stop the nearest car of the street, take its driver out and let them go', function(player)
    local near = ScarlettGetStreetCars(GetEntityCoords(GetPlayerPed(player.number)), 45.0)
    equal(#near, 0)
    for _, one in ipairs(near) do
        if not one.busy then
            local ok, driver = ScarlettStopStreetCar(one.car)
            if ok then ScarlettPedTasks(driver, { { leave = true }, { hands = 5000 } }) end
            ScarlettFreeStreetCar(one.car)  -- gets in again, and goes on its way
            break
        end
    end
end)

-- ES: Un coche de un recurso no es de la calle
test('A car of a resource is not of the street', function()
    local car = CreateVehicle(0xE35F4C932B2E9C3F, 30.0, 20.0, 5.0, 90.0, true, true)
    equal(GetEntityPopulationType(car), 7)  -- 5 would be one of the street
    equal({ ScarlettStopStreetCar(car) }, { false, 'nobody of the street drives it' })
    equal({ ScarlettFreeStreetCar(car) }, { false, 'nobody has it' })
    DeleteEntity(car)
end)

-- ES: Saber lo que hay en la calle aunque solo haya un jugador
test('To know what is in the street also with only one player', function()
    ScarlettWatchStreet(true)
    ScarlettWatchStreet(false)
end)
