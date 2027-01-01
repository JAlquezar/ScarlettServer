-- Scarlett Lab (Apache-2.0). What can be seen of the functions, in groups. The first name of each one is also what it is called by.
-- A look has more than one function only when they cannot be told apart. What it does is in functions_client.lua, or in server.lua for the group 'server'.
Groups = { 'car', 'things', 'people', 'camera', 'screen', 'map', 'world', 'values', 'server' }
Looks = {
    car = {
        { { 'CreateVehicle', 'DeleteVehicle' }, 'There is a car in front of you for five seconds, then it goes away, and it comes back', 'Delante de ti hay un coche cinco segundos, se va, y vuelve' },
        { { 'SetVehicleCustomPrimaryColour' }, 'The car in front of you is red, and then green, and so on', 'El coche de delante es rojo, luego verde, y así' },
        { { 'SetVehicleNumberPlateText' }, 'The plate of the car says SCARLETT', 'La matrícula del coche dice SCARLETT' },
        { { 'SetVehicleDirtLevel' }, 'The car is very dirty, and four seconds later it is clean', 'El coche está muy sucio, y a los cuatro segundos limpio' },
        { { 'SetVehicleDoorOpen', 'SetVehicleDoorShut' }, 'The door of the driver opens and closes by itself', 'La puerta del conductor se abre y se cierra sola' },
        { { 'SetVehicleDoorsShut' }, 'All the doors are open, and then they close together', 'Todas las puertas están abiertas, y luego se cierran a la vez' },
        { { 'RollDownWindow', 'RollUpWindow' }, 'The window of the driver goes down, and up again', 'La ventanilla del conductor baja, y vuelve a subir' },
        { { 'SmashVehicleWindow' }, 'The window of the driver is broken', 'La ventanilla del conductor está rota' },
        { { 'SetVehicleWindowTint' }, 'The windows of the car are dark', 'Los cristales del coche son oscuros' },
        { { 'SetVehicleTyreBurst', 'SetVehicleFixed' }, 'A wheel in front is flat, and five seconds later the car is like new', 'Una rueda de delante está pinchada, y a los cinco segundos el coche está como nuevo' },
        { { 'SetVehicleEngineOn' }, 'The engine of the car starts, and stops five seconds later. You can hear it', 'El motor del coche arranca, y se para a los cinco segundos. Se oye' },
        { { 'SetVehicleLights' }, 'The lights of the car go on and off', 'Las luces del coche se encienden y se apagan' },
        { { 'SetVehicleFullbeam' }, 'The lights of the car go from low to high, and back', 'Las luces del coche pasan de cortas a largas, y vuelven' },
        { { 'SetVehicleIndicatorLights' }, 'The lights that tell where it turns blink on one side, and then on the other one', 'Los intermitentes del coche parpadean de un lado, y luego del otro' },
        { { 'SetEntityVelocity' }, 'The car jumps every three seconds', 'El coche da un salto cada tres segundos' },
        { { 'SetVehicleForwardSpeed' }, 'The car shoots forward by itself, and is back in its place a little later', 'El coche sale disparado hacia delante él solo, y al rato vuelve a su sitio' },
        { { 'SetPedIntoVehicle' }, 'You are in the seat of the driver, without having opened the door', 'Estás en el asiento del conductor, sin haber abierto la puerta' },
        { { 'SetVehicleDoorsLocked' }, 'Try to get in the car: it is locked', 'Intenta subir al coche: está cerrado' },
        { { 'SetVehicleUndriveable' }, 'Get in the car and try to drive: it does not move', 'Sube al coche e intenta conducir: no se mueve' },
    },
    things = {
        { { 'CreateObject', 'DeleteObject' }, 'There is a thing on the ground for five seconds, then it goes away, and it comes back', 'Hay un objeto en el suelo cinco segundos, se va, y vuelve' },
        { { 'SetEntityAlpha', 'ResetEntityAlpha' }, 'The thing can almost be seen through, and then it is whole again', 'El objeto casi se transparenta, y luego vuelve a verse entero' },
        { { 'SetEntityVisible' }, 'The thing comes and goes every two seconds', 'El objeto aparece y desaparece cada dos segundos' },
        { { 'SetEntityHeading' }, 'The thing turns on the ground, a little each time', 'El objeto gira en el suelo, un poco cada vez' },
        { { 'SetEntityRotation' }, 'The thing leans to one side, and stands up again', 'El objeto se inclina hacia un lado, y vuelve a ponerse recto' },
        { { 'SetEntityCoords' }, 'The thing changes its place from left to right, and back', 'El objeto cambia de sitio de izquierda a derecha, y vuelve' },
        { { 'FreezeEntityPosition' }, 'The thing stays in the air, higher than your head, without falling', 'El objeto se queda en el aire, más alto que tu cabeza, sin caerse' },
        { { 'AttachEntityToEntity', 'DetachEntity' }, 'The thing goes over your head and follows you when you walk. Eight seconds later it lets go', 'El objeto va encima de tu cabeza y te sigue al andar. A los ocho segundos se suelta' },
    },
    people = {
        { { 'CreatePed', 'DeletePed' }, 'Somebody like you is in front of you for five seconds, then they go away, and come back', 'Alguien como tú está delante de ti cinco segundos, se va, y vuelve' },
        { { 'TaskHandsUp', 'ClearPedTasks' }, 'They put their hands up, and five seconds later they put them down', 'Levanta las manos, y a los cinco segundos las baja' },
        { { 'TaskTurnPedToFaceEntity' }, 'They have their back to you, and turn to look at you', 'Está de espaldas a ti, y se gira para mirarte' },
        { { 'TaskGoToEntity' }, 'They come walking to you from ten meters away', 'Viene andando hacia ti desde diez metros' },
        { { 'TaskJump' }, 'They jump every four seconds', 'Salta cada cuatro segundos' },
        { { 'TaskWanderStandard' }, 'They go for a walk by themselves', 'Se va a dar una vuelta' },
        { { 'GiveWeaponToPed' }, 'They have a pistol in the hand', 'Tiene una pistola en la mano' },
        { { 'SetEntityHealth' }, 'They fall to the ground three seconds later', 'A los tres segundos cae al suelo' },
        { { 'TaskEnterVehicle', 'TaskLeaveVehicle' }, 'They get in the car, and get out of it a while later', 'Sube al coche, y al rato se baja' },
    },
    camera = {
        { { 'CreateCamWithParams', 'PointCamAtEntity', 'SetCamActive', 'RenderScriptCams', 'DestroyCam' }, 'For six seconds you see yourself from above. Then the camera is the one of always', 'Durante seis segundos te ves desde arriba. Luego la cámara es la de siempre' },
        { { 'SetCamCoord' }, 'The camera goes around you', 'La cámara da vueltas a tu alrededor' },
        { { 'SetCamFov' }, 'You see yourself from far away, and little by little nearer, without the camera moving', 'Te ves de lejos, y poco a poco más cerca, sin que la cámara se mueva' },
        { { 'ShakeGameplayCam', 'StopGameplayCamShaking' }, 'The picture shakes for four seconds, and is still for other four', 'La imagen tiembla cuatro segundos, y se queda quieta otros cuatro' },
        { { 'SetFollowPedCamViewMode' }, 'The camera is nearer or further away every four seconds', 'La cámara está más cerca o más lejos cada cuatro segundos' },
    },
    screen = {
        { { 'DoScreenFadeOut', 'DoScreenFadeIn' }, 'The picture goes black little by little, and comes back', 'La imagen se pone negra poco a poco, y vuelve' },
        { { 'SetNightvision' }, 'For five seconds everything is as with night glasses', 'Durante cinco segundos todo se ve como con gafas de noche' },
        { { 'DrawRect' }, 'There is a red box in the middle of the left side', 'Hay un cuadro rojo en el centro del lado izquierdo' },
        { { 'SetTextFont', 'SetTextScale', 'SetTextColour', 'SetTextEntry', 'AddTextComponentString', 'DrawText' }, 'In the middle of the left side it says SCARLETT, in yellow', 'En el centro del lado izquierdo dice SCARLETT, en amarillo' },
        { { 'DrawLine' }, 'A red line goes from your feet to five meters ahead', 'Una línea roja va de tus pies a cinco metros delante' },
        { { 'DrawBox' }, 'There is a box that can be seen through, blue, in front of you', 'Delante de ti hay una caja azul que se transparenta' },
        { { 'DrawLightWithRange' }, 'The ground in front of you has a red light. At night or in the shade it is seen better', 'El suelo de delante tiene una luz roja. De noche o a la sombra se ve mejor' },
        { { 'World3dToScreen2d' }, 'There is a red square over the place that is five meters ahead, and it stays there when you move the camera', 'Hay un cuadrado rojo sobre el sitio que está cinco metros delante, y se queda ahí cuando mueves la cámara' },
        { { 'BeginTextCommandThefeedPost', 'AddTextComponentSubstringPlayerName', 'EndTextCommandThefeedPostTicker' }, 'A notice says: Scarlett, a notice', 'Un aviso dice: Scarlett, a notice' },
        { { 'BeginTextCommandDisplayHelp', 'EndTextCommandDisplayHelp' }, 'A box of help says: Scarlett, some help', 'Un cuadro de ayuda dice: Scarlett, some help' },
    },
    map = {
        { { 'SetNewWaypoint' }, 'The map takes you to a place 200 meters ahead, as if you had marked it', 'El mapa te lleva a un sitio 200 metros delante, como si lo hubieras marcado tú' },
        { { 'SetBlipScale' }, 'There is a mark on the map near you, that is big and then small', 'En el mapa hay una marca cerca de ti, que es grande y luego pequeña' },
        { { 'SetBlipAlpha' }, 'There is a mark on the map near you that almost cannot be seen, and then it is whole', 'En el mapa hay una marca cerca de ti que casi no se ve, y luego se ve entera' },
        { { 'SetBlipFlashes' }, 'There is a mark on the map near you, and it blinks', 'En el mapa hay una marca cerca de ti, y parpadea' },
        { { 'AddBlipForEntity' }, 'Somebody walks near you, and a mark on the map goes with them', 'Alguien anda cerca de ti, y una marca del mapa va con él' },
    },
    world = {
        { { 'SetWeatherTypeNowPersist' }, 'It rains', 'Llueve' },
        { { 'NetworkOverrideClockTime' }, 'It is midnight, and ten seconds later it is noon', 'Es medianoche, y a los diez segundos mediodía' },
        { { 'SetTimeScale' }, 'For four seconds everything goes slowly, and then as always', 'Durante cuatro segundos todo va despacio, y luego como siempre' },
        { { 'StartScriptFire', 'RemoveScriptFire' }, 'There is a fire twelve meters ahead, and eight seconds later it goes out', 'Hay un fuego doce metros delante, y a los ocho segundos se apaga' },
        { { 'AddExplosion' }, 'Something explodes forty meters ahead', 'Algo explota cuarenta metros delante' },
    },
    values = {
        { { 'GetEntitySpeed' }, 'The number on the left is how fast you go, in km/h: zero when you stand, more when you run', 'El número de la izquierda es lo rápido que vas, en km/h: cero de pie, más al correr' },
        { { 'GetEntityHeading' }, 'The number on the left is where you look: 0 in the north, 90 in the west, 180 in the south and 270 in the east', 'El número de la izquierda es hacia dónde miras: 0 al norte, 90 al oeste, 180 al sur y 270 al este' },
        { { 'GetEntityHealth' }, 'The number on the left is your health: it goes down when something hurts you', 'El número de la izquierda es tu vida: baja cuando algo te hace daño' },
        { { 'GetClockHours', 'GetClockMinutes' }, 'The hour on the left is the one of your phone', 'La hora de la izquierda es la de tu móvil' },
        { { 'GetGroundZFor_3dCoord' }, 'There is a circle on the ground under you, also when you jump or go up some stairs', 'Hay un círculo en el suelo debajo de ti, también al saltar o al subir una escalera' },
        { { 'IsPedRunning', 'IsPedSprinting' }, 'The word on the left is true only while you run', 'La palabra de la izquierda es true solo mientras corres' },
        { { 'IsPedJumping' }, 'The word on the left is true only while you jump', 'La palabra de la izquierda es true solo mientras saltas' },
        { { 'IsPedInAnyVehicle' }, 'Get in a car and out again: the word on the left is true only while you are in it', 'Sube a un coche y baja: la palabra de la izquierda es true solo mientras estás dentro' },
        { { 'IsPedSwimming' }, 'The word on the left is true only while you swim. If there is no water near, leave it for another day', 'La palabra de la izquierda es true solo mientras nadas. Si no hay agua cerca, déjala para otro día' },
    },
    server = {
        { { 'SetEntityCoords' }, 'You are six meters further ahead than you were', 'Estás seis metros más adelante de donde estabas' },
        { { 'SetEntityHeading' }, 'You look at the north', 'Miras al norte' },
        { { 'FreezeEntityPosition' }, 'You cannot walk for six seconds, and then you can', 'No puedes andar durante seis segundos, y luego sí' },
        { { 'SetPlayerWantedLevel', 'ClearPlayerWantedLevel' }, 'You have a star of the police for six seconds, and then none', 'Tienes una estrella de policía seis segundos, y luego ninguna' },
        { { 'CreateVehicle', 'SetVehicleCustomPrimaryColour', 'SetVehicleNumberPlateText' }, 'There is a red car at your right, with the plate SERVER', 'A tu derecha hay un coche rojo, con la matrícula SERVER' },
        { { 'SetVehicleDoorsLocked' }, 'There is a car at your right. Try to get in: it is locked', 'A tu derecha hay un coche. Intenta subir: está cerrado' },
        { { 'SetPedIntoVehicle' }, 'You are in the seat of the driver of a car, without having opened the door', 'Estás en el asiento del conductor de un coche, sin haber abierto la puerta' },
        { { 'CreatePed', 'TaskGoToCoordAnyMeans' }, 'A guard comes walking to you from twelve meters ahead, and stands still beside you', 'Un guardia viene andando hacia ti desde doce metros delante, y se queda quieto a tu lado' },
        { { 'ScarlettPedTasks' }, 'A guard runs to the car at your right, drives it some eighty meters ahead, gets out, puts their hands up for five seconds, and goes for a walk', 'Un guardia corre al coche de tu derecha, lo lleva unos ochenta metros delante, se baja, levanta las manos cinco segundos, y se va a dar una vuelta' },
        { { 'TaskCombatPed' }, 'Two guards fight each other, twelve meters ahead', 'Dos guardias se pelean, doce metros delante' },
    },
}

-- Each look with its name and its side: 'server:SetEntityCoords' is not the one that the game of the player has.
AllLooks, LookOf = {}, {}
for _, group in ipairs(Groups) do
    for _, one in ipairs(Looks[group]) do
        local side = group == 'server' and 'server' or 'client'
        local look = { id = side .. ':' .. one[1][1], group = group, side = side, functions = one[1], en = one[2], es = one[3] }
        AllLooks[#AllLooks + 1], LookOf[look.id] = look, look
    end
end
