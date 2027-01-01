-- ES: Saber quién entra en un sitio y quién sale
test('Know who goes into a place and who leaves it', function(player)
    local shop, inside = CreateColshapeSphere(100.0, 50.0, 8.0, 5.0), nil
    local enter = AddEventHandler('onColshapeEnter', function(entity, shape) if shape == shop then inside = entity end end)
    local exit = AddEventHandler('onColshapeExit', function(_, shape) if shape == shop then inside = nil end end)
    player:goes(101.0, 50.0, 8.0)
    Wait(300)
    equal(inside, GetPlayerPed(player.number))
    player:goes(200.0, 50.0, 8.0)
    Wait(300)
    equal(inside, nil)
    DeleteColshape(shop)
    equal(DoesColshapeExist(shop), false)
    RemoveEventHandler(enter)
    RemoveEventHandler(exit)
end)

-- ES: Las formas que puede tener
test('The shapes that it may have', function()
    local circle = CreateColshapeCircle(0.0, 0.0, 10.0)  -- without height
    local cylinder = CreateColshapeCylinder(0.0, 0.0, 0.0, 10.0, 4.0)
    local box = CreateColshapeCuboid(0.0, 0.0, 0.0, 10.0, 6.0, 4.0)
    local turned = CreateColshapeRectangle(0.0, 0.0, 0.0, 10.0, 6.0, 45.0)
    local corners = CreateColshapePolygon(0.0, 10.0, { 0, 0, 10, 0, 10, 10, 0, 10 })
    local ball = CreateColshapeSphere(0.0, 0.0, 0.0, 10.0)
    equal(IsPointInsideColshape(circle, 3.0, 3.0, 900.0), true)
    equal(IsPointInsideColshape(corners, 5.0, 5.0, 5.0), true)
    equal({ IsColshapeCircle(circle), IsColshapeCylinder(cylinder), IsColshapeCuboid(box) }, { true, true, true })
    equal({ IsColshapeRectangle(turned), IsColshapePolygon(corners), IsColshapeSphere(ball) }, { true, true, true })
    equal(select(4, GetColshapeCircleData(circle)), 10.0)
    equal(select(5, GetColshapeCylinderData(cylinder)), 10.0)
    equal(select(5, GetColshapeCuboidData(box)), 10.0)
    equal(select(7, GetColshapeRectangleData(turned)), 45.0)
    equal(select(3, GetColshapePolygonData(corners)), 10.0)
    equal(select(5, GetColshapeSphereData(ball)), 10.0)
    for _, shape in ipairs({ circle, cylinder, box, turned, corners, ball }) do DeleteColshape(shape) end
end)

-- ES: Que solo cuenten los vehículos, y lo que hay alrededor
test('Only vehicles count, and what there is around', function()
    local area = CreateColshapeSphere(10.0, 20.0, 5.0, 30.0)
    SetColshapeEntityType(area, 11, false)  -- 11 is the players
    equal(IsColshapeEntityTypeSet(area, 11), false)
    local car = CreateVehicle(0x1234567812345678, 10.0, 20.0, 5.0, 90.0, true, true)
    equal(GetEntitiesInRadius(10.0, 20.0, 5.0, 30.0, 2), { car })  -- 2 is vehicles and 1 is people
    DeleteEntity(car)
    DeleteColshape(area)
end)
