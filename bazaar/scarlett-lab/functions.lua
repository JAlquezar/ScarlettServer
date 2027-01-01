-- Scarlett Lab (Apache-2.0). What can be seen of the functions, in groups. The first name of each one is also what it is called by.
-- A look has more than one function only when they cannot be told apart. What it does is in functions_client.lua, or in server.lua for the group 'server'.
Groups = { 'car', 'things', 'people', 'camera', 'screen', 'map', 'world', 'values', 'server' }
Looks = {
    car = {
        { { 'CreateVehicle', 'DeleteVehicle' }, 'There is a car in front of you for five seconds, then it goes away, and it comes back', 'Delante de ti hay un coche cinco segundos, se va, y vuelve', 'Na sua frente há um carro por cinco segundos, ele some, e volta' },
        { { 'SetVehicleCustomPrimaryColour' }, 'The car in front of you is red, and then green, and so on', 'El coche de delante es rojo, luego verde, y así', 'O carro da frente é vermelho, depois verde, e assim por diante' },
        { { 'SetVehicleNumberPlateText' }, 'The plate of the car says SCARLETT', 'La matrícula del coche dice SCARLETT', 'A placa do carro diz SCARLETT' },
        { { 'SetVehicleDirtLevel' }, 'The car is very dirty, and four seconds later it is clean', 'El coche está muy sucio, y a los cuatro segundos limpio', 'O carro está muito sujo, e quatro segundos depois limpo' },
        { { 'SetVehicleDoorOpen', 'SetVehicleDoorShut' }, 'The door of the driver opens and closes by itself', 'La puerta del conductor se abre y se cierra sola', 'A porta do motorista abre e fecha sozinha' },
        { { 'SetVehicleDoorsShut' }, 'All the doors are open, and then they close together', 'Todas las puertas están abiertas, y luego se cierran a la vez', 'Todas as portas estão abertas, e depois fecham ao mesmo tempo' },
        { { 'RollDownWindow', 'RollUpWindow' }, 'The window of the driver goes down, and up again', 'La ventanilla del conductor baja, y vuelve a subir', 'O vidro do motorista desce, e volta a subir' },
        { { 'SmashVehicleWindow' }, 'The window of the driver is broken', 'La ventanilla del conductor está rota', 'O vidro do motorista está quebrado' },
        { { 'SetVehicleWindowTint' }, 'The windows of the car are dark', 'Los cristales del coche son oscuros', 'Os vidros do carro são escuros' },
        { { 'SetVehicleTyreBurst', 'SetVehicleFixed' }, 'A wheel in front is flat, and five seconds later the car is like new', 'Una rueda de delante está pinchada, y a los cinco segundos el coche está como nuevo', 'Um pneu da frente está furado, e cinco segundos depois o carro está como novo' },
        { { 'SetVehicleEngineOn' }, 'The engine of the car starts, and stops five seconds later. You can hear it', 'El motor del coche arranca, y se para a los cinco segundos. Se oye', 'O motor do carro liga, e desliga cinco segundos depois. Dá para ouvir' },
        { { 'SetVehicleLights' }, 'The lights of the car go on and off', 'Las luces del coche se encienden y se apagan', 'As luzes do carro acendem e apagam' },
        { { 'SetVehicleFullbeam' }, 'The lights of the car go from low to high, and back', 'Las luces del coche pasan de cortas a largas, y vuelven', 'Os faróis do carro passam de baixos a altos, e voltam' },
        { { 'SetVehicleIndicatorLights' }, 'The lights that tell where it turns blink on one side, and then on the other one', 'Los intermitentes del coche parpadean de un lado, y luego del otro', 'As setas do carro piscam de um lado, e depois do outro' },
        { { 'SetEntityVelocity' }, 'The car jumps every three seconds', 'El coche da un salto cada tres segundos', 'O carro dá um pulo a cada três segundos' },
        { { 'SetVehicleForwardSpeed' }, 'The car shoots forward by itself, and is back in its place a little later', 'El coche sale disparado hacia delante él solo, y al rato vuelve a su sitio', 'O carro dispara para a frente sozinho, e pouco depois volta ao lugar' },
        { { 'SetPedIntoVehicle' }, 'You are in the seat of the driver, without having opened the door', 'Estás en el asiento del conductor, sin haber abierto la puerta', 'Você está no banco do motorista, sem ter aberto a porta' },
        { { 'SetVehicleDoorsLocked' }, 'Try to get in the car: it is locked', 'Intenta subir al coche: está cerrado', 'Tente entrar no carro: está trancado' },
        { { 'SetVehicleUndriveable' }, 'Get in the car and try to drive: it does not move', 'Sube al coche e intenta conducir: no se mueve', 'Entre no carro e tente dirigir: ele não anda' },
    },
    things = {
        { { 'CreateObject', 'DeleteObject' }, 'There is a thing on the ground for five seconds, then it goes away, and it comes back', 'Hay un objeto en el suelo cinco segundos, se va, y vuelve', 'Há um objeto no chão por cinco segundos, ele some, e volta' },
        { { 'SetEntityAlpha', 'ResetEntityAlpha' }, 'The thing can almost be seen through, and then it is whole again', 'El objeto casi se transparenta, y luego vuelve a verse entero', 'O objeto fica quase transparente, e depois volta a aparecer inteiro' },
        { { 'SetEntityVisible' }, 'The thing comes and goes every two seconds', 'El objeto aparece y desaparece cada dos segundos', 'O objeto aparece e desaparece a cada dois segundos' },
        { { 'SetEntityHeading' }, 'The thing turns on the ground, a little each time', 'El objeto gira en el suelo, un poco cada vez', 'O objeto gira no chão, um pouco de cada vez' },
        { { 'SetEntityRotation' }, 'The thing leans to one side, and stands up again', 'El objeto se inclina hacia un lado, y vuelve a ponerse recto', 'O objeto se inclina para um lado, e volta a ficar reto' },
        { { 'SetEntityCoords' }, 'The thing changes its place from left to right, and back', 'El objeto cambia de sitio de izquierda a derecha, y vuelve', 'O objeto muda de lugar da esquerda para a direita, e volta' },
        { { 'FreezeEntityPosition' }, 'The thing stays in the air, higher than your head, without falling', 'El objeto se queda en el aire, más alto que tu cabeza, sin caerse', 'O objeto fica no ar, mais alto que a sua cabeça, sem cair' },
        { { 'AttachEntityToEntity', 'DetachEntity' }, 'The thing goes over your head and follows you when you walk. Eight seconds later it lets go', 'El objeto va encima de tu cabeza y te sigue al andar. A los ocho segundos se suelta', 'O objeto fica em cima da sua cabeça e segue você ao andar. Oito segundos depois se solta' },
    },
    people = {
        { { 'CreatePed', 'DeletePed' }, 'Somebody like you is in front of you for five seconds, then they go away, and come back', 'Alguien como tú está delante de ti cinco segundos, se va, y vuelve', 'Alguém como você está na sua frente por cinco segundos, some, e volta' },
        { { 'ScarlettUseSeat', 'ScarlettFindSeat', 'ScarlettLeaveSeat' }, 'Stand beside a bench or a chair of the city. Your character goes there and sits, and ten seconds later gets up', 'Ponte al lado de un banco o una silla de la ciudad. Tu personaje va y se sienta, y a los diez segundos se levanta', 'Fique ao lado de um banco ou de uma cadeira da cidade. O seu personagem vai até lá e se senta, e dez segundos depois se levanta' },
        { { 'TaskHandsUp', 'ClearPedTasks' }, 'They put their hands up, and five seconds later they put them down', 'Levanta las manos, y a los cinco segundos las baja', 'Levanta as mãos, e cinco segundos depois abaixa' },
        { { 'TaskTurnPedToFaceEntity' }, 'They have their back to you, and turn to look at you', 'Está de espaldas a ti, y se gira para mirarte', 'Está de costas para você, e se vira para olhar você' },
        { { 'TaskGoToEntity' }, 'They come walking to you from ten meters away', 'Viene andando hacia ti desde diez metros', 'Vem andando até você desde dez metros' },
        { { 'TaskJump' }, 'They jump every four seconds', 'Salta cada cuatro segundos', 'Pula a cada quatro segundos' },
        { { 'TaskWanderStandard' }, 'They go for a walk by themselves', 'Se va a dar una vuelta', 'Sai para dar uma volta' },
        { { 'GiveWeaponToPed' }, 'They have a pistol in the hand', 'Tiene una pistola en la mano', 'Tem uma pistola na mão' },
        { { 'SetEntityHealth' }, 'They fall to the ground three seconds later', 'A los tres segundos cae al suelo', 'Três segundos depois cai no chão' },
        { { 'SetPedComponentVariation', 'GetNumberOfPedDrawableVariations' }, 'Your own trousers change every five seconds, and you never go without them', 'Tus propios pantalones cambian cada cinco segundos, y nunca te quedas sin ellos', 'As suas próprias calças mudam a cada cinco segundos, e você nunca fica sem elas' },
        { { 'SetPedPropIndex', 'ClearPedProp', 'GetNumberOfPedPropDrawableVariations' }, 'You have a hat for five seconds, then none, and then another one', 'Llevas un sombrero o una gorra cinco segundos, luego nada, y luego otro', 'Você tem um chapéu ou um boné por cinco segundos, depois nada, e depois outro' },
        { { 'TaskEnterVehicle', 'TaskLeaveVehicle' }, 'They get in the car, and get out of it a while later', 'Sube al coche, y al rato se baja', 'Entra no carro, e pouco depois sai' },
    },
    camera = {
        { { 'CreateCamWithParams', 'PointCamAtEntity', 'SetCamActive', 'RenderScriptCams', 'DestroyCam' }, 'For six seconds you see yourself from above. Then the camera is the one of always', 'Durante seis segundos te ves desde arriba. Luego la cámara es la de siempre', 'Por seis segundos você se vê de cima. Depois a câmera é a de sempre' },
        { { 'SetCamCoord' }, 'The camera goes around you', 'La cámara da vueltas a tu alrededor', 'A câmera dá voltas ao seu redor' },
        { { 'SetCamFov' }, 'You see yourself from far away, and little by little nearer, without the camera moving', 'Te ves de lejos, y poco a poco más cerca, sin que la cámara se mueva', 'Você se vê de longe, e aos poucos mais perto, sem a câmera se mexer' },
        { { 'ShakeGameplayCam', 'StopGameplayCamShaking' }, 'The picture shakes for four seconds, and is still for other four', 'La imagen tiembla cuatro segundos, y se queda quieta otros cuatro', 'A imagem treme por quatro segundos, e fica parada outros quatro' },
        { { 'SetFollowPedCamViewMode' }, 'The camera is nearer or further away every four seconds', 'La cámara está más cerca o más lejos cada cuatro segundos', 'A câmera fica mais perto ou mais longe a cada quatro segundos' },
    },
    screen = {
        { { 'DoScreenFadeOut', 'DoScreenFadeIn' }, 'The picture goes black little by little, and comes back', 'La imagen se pone negra poco a poco, y vuelve', 'A imagem fica preta aos poucos, e volta' },
        { { 'SetNightvision' }, 'For five seconds everything is as with night glasses', 'Durante cinco segundos todo se ve como con gafas de noche', 'Por cinco segundos tudo aparece como com óculos de visão noturna' },
        { { 'DrawRect' }, 'There is a red box in the middle of the left side', 'Hay un cuadro rojo en el centro del lado izquierdo', 'Há uma caixa vermelha no centro do lado esquerdo' },
        { { 'SetTextFont', 'SetTextScale', 'SetTextColour', 'SetTextEntry', 'AddTextComponentString', 'DrawText' }, 'In the middle of the left side it says SCARLETT, in yellow', 'En el centro del lado izquierdo dice SCARLETT, en amarillo', 'No centro do lado esquerdo diz SCARLETT, em amarelo' },
        { { 'DrawLine' }, 'A red line goes from your feet to five meters ahead', 'Una línea roja va de tus pies a cinco metros delante', 'Uma linha vermelha vai dos seus pés até cinco metros à frente' },
        { { 'DrawBox' }, 'There is a box that can be seen through, blue, in front of you', 'Delante de ti hay una caja azul que se transparenta', 'Na sua frente há uma caixa azul transparente' },
        { { 'DrawLightWithRange' }, 'The ground in front of you has a red light. At night or in the shade it is seen better', 'El suelo de delante tiene una luz roja. De noche o a la sombra se ve mejor', 'O chão da frente tem uma luz vermelha. De noite ou na sombra dá para ver melhor' },
        { { 'World3dToScreen2d' }, 'There is a red square over the place that is five meters ahead, and it stays there when you move the camera', 'Hay un cuadrado rojo sobre el sitio que está cinco metros delante, y se queda ahí cuando mueves la cámara', 'Há um quadrado vermelho em cima do lugar que está cinco metros à frente, e ele fica ali quando você mexe a câmera' },
        { { 'BeginTextCommandThefeedPost', 'AddTextComponentSubstringPlayerName', 'EndTextCommandThefeedPostTicker' }, 'A notice says: Scarlett, a notice', 'Un aviso dice: Scarlett, a notice', 'Um aviso diz: Scarlett, a notice' },
        { { 'BeginTextCommandDisplayHelp', 'EndTextCommandDisplayHelp' }, 'A box of help says: Scarlett, some help', 'Un cuadro de ayuda dice: Scarlett, some help', 'Uma caixa de ajuda diz: Scarlett, some help' },
    },
    map = {
        { { 'SetNewWaypoint' }, 'The map takes you to a place 200 meters ahead, as if you had marked it', 'El mapa te lleva a un sitio 200 metros delante, como si lo hubieras marcado tú', 'O mapa leva você a um lugar 200 metros à frente, como se você o tivesse marcado' },
        { { 'SetBlipScale' }, 'There is a mark on the map near you, that is big and then small', 'En el mapa hay una marca cerca de ti, que es grande y luego pequeña', 'No mapa há uma marca perto de você, que é grande e depois pequena' },
        { { 'SetBlipAlpha' }, 'There is a mark on the map near you that almost cannot be seen, and then it is whole', 'En el mapa hay una marca cerca de ti que casi no se ve, y luego se ve entera', 'No mapa há uma marca perto de você que quase não aparece, e depois aparece inteira' },
        { { 'SetBlipFlashes' }, 'There is a mark on the map near you, and it blinks', 'En el mapa hay una marca cerca de ti, y parpadea', 'No mapa há uma marca perto de você, e ela pisca' },
        { { 'ScarlettMapPlates' }, 'Open the big map. Around you there are four small dark plates that say N, S, E and W, each one on its side', 'Abre el mapa grande. A tu alrededor hay cuatro placas pequeñas y oscuras que dicen N, S, E y W, cada una en su lado', 'Abra o mapa grande. Ao seu redor há quatro placas pequenas e escuras que dizem N, S, E e W, cada uma do seu lado' },
        { { 'AddBlipForEntity' }, 'Somebody walks near you, and a mark on the map goes with them', 'Alguien anda cerca de ti, y una marca del mapa va con él', 'Alguém anda perto de você, e uma marca do mapa vai com essa pessoa' },
    },
    world = {
        { { 'SetWeatherTypeNowPersist' }, 'It rains', 'Llueve', 'Chove' },
        { { 'NetworkOverrideClockTime' }, 'It is midnight, and ten seconds later it is noon', 'Es medianoche, y a los diez segundos mediodía', 'É meia-noite, e dez segundos depois meio-dia' },
        { { 'SetTimeScale' }, 'For four seconds everything goes slowly, and then as always', 'Durante cuatro segundos todo va despacio, y luego como siempre', 'Por quatro segundos tudo vai devagar, e depois como sempre' },
        { { 'StartScriptFire', 'RemoveScriptFire' }, 'There is a fire twelve meters ahead, and eight seconds later it goes out', 'Hay un fuego doce metros delante, y a los ocho segundos se apaga', 'Há um fogo doze metros à frente, e oito segundos depois ele apaga' },
        { { 'AddExplosion' }, 'Something explodes forty meters ahead', 'Algo explota cuarenta metros delante', 'Algo explode quarenta metros à frente' },
    },
    values = {
        { { 'GetEntitySpeed' }, 'The number on the left is how fast you go, in km/h: zero when you stand, more when you run', 'El número de la izquierda es lo rápido que vas, en km/h: cero de pie, más al correr', 'O número da esquerda é a sua velocidade, em km/h: zero parado, mais ao correr' },
        { { 'GetEntityHeading' }, 'The number on the left is where you look: 0 in the north, 90 in the west, 180 in the south and 270 in the east', 'El número de la izquierda es hacia dónde miras: 0 al norte, 90 al oeste, 180 al sur y 270 al este', 'O número da esquerda é para onde você olha: 0 ao norte, 90 a oeste, 180 ao sul e 270 a leste' },
        { { 'GetEntityHealth' }, 'The number on the left is your health: it goes down when something hurts you', 'El número de la izquierda es tu vida: baja cuando algo te hace daño', 'O número da esquerda é a sua saúde: desce quando algo machuca você' },
        { { 'GetClockHours', 'GetClockMinutes' }, 'The hour on the left is the one of your phone', 'La hora de la izquierda es la de tu móvil', 'A hora da esquerda é a do seu celular' },
        { { 'GetGroundZFor_3dCoord' }, 'There is a circle on the ground under you, also when you jump or go up some stairs', 'Hay un círculo en el suelo debajo de ti, también al saltar o al subir una escalera', 'Há um círculo no chão embaixo de você, também ao pular ou subir uma escada' },
        { { 'IsPedRunning', 'IsPedSprinting' }, 'The word on the left is true only while you run', 'La palabra de la izquierda es true solo mientras corres', 'A palavra da esquerda é true só enquanto você corre' },
        { { 'IsPedJumping' }, 'The word on the left is true only while you jump', 'La palabra de la izquierda es true solo mientras saltas', 'A palavra da esquerda é true só enquanto você pula' },
        { { 'IsPedInAnyVehicle' }, 'Get in a car and out again: the word on the left is true only while you are in it', 'Sube a un coche y baja: la palabra de la izquierda es true solo mientras estás dentro', 'Entre em um carro e saia: a palavra da esquerda é true só enquanto você está dentro' },
        { { 'IsPedSwimming' }, 'The word on the left is true only while you swim. If there is no water near, leave it for another day', 'La palabra de la izquierda es true solo mientras nadas. Si no hay agua cerca, déjala para otro día', 'A palavra da esquerda é true só enquanto você nada. Se não houver água por perto, deixe para outro dia' },
    },
    server = {
        { { 'SetEntityCoords' }, 'You are six meters further ahead than you were', 'Estás seis metros más adelante de donde estabas', 'Você está seis metros mais à frente de onde estava' },
        { { 'SetEntityHeading' }, 'You look at the north', 'Miras al norte', 'Você olha para o norte' },
        { { 'FreezeEntityPosition' }, 'You cannot walk for six seconds, and then you can', 'No puedes andar durante seis segundos, y luego sí', 'Você não pode andar por seis segundos, e depois pode' },
        { { 'SetPlayerWantedLevel', 'ClearPlayerWantedLevel' }, 'You have a star of the police for six seconds, and then none', 'Tienes una estrella de policía seis segundos, y luego ninguna', 'Você tem uma estrela de polícia por seis segundos, e depois nenhuma' },
        { { 'CreateVehicle', 'SetVehicleCustomPrimaryColour', 'SetVehicleNumberPlateText' }, 'There is a red car at your right, with the plate SERVER', 'A tu derecha hay un coche rojo, con la matrícula SERVER', 'À sua direita há um carro vermelho, com a placa SERVER' },
        { { 'SetVehicleDoorsLocked' }, 'There is a car at your right. Try to get in: it is locked', 'A tu derecha hay un coche. Intenta subir: está cerrado', 'À sua direita há um carro. Tente entrar: está trancado' },
        { { 'SetPedIntoVehicle' }, 'You are in the seat of the driver of a car, without having opened the door', 'Estás en el asiento del conductor de un coche, sin haber abierto la puerta', 'Você está no banco do motorista de um carro, sem ter aberto a porta' },
        { { 'CreatePed', 'TaskGoToCoordAnyMeans' }, 'A guard comes walking to you from twelve meters ahead, and stands still beside you', 'Un guardia viene andando hacia ti desde doce metros delante, y se queda quieto a tu lado', 'Um guarda vem andando até você de doze metros à frente, e fica parado ao seu lado' },
        { { 'ScarlettPedTasks' }, 'A guard runs to the car at your right, drives it some eighty meters ahead, gets out, puts their hands up for five seconds, and goes for a walk', 'Un guardia corre al coche de tu derecha, lo lleva unos ochenta metros delante, se baja, levanta las manos cinco segundos, y se va a dar una vuelta', 'Um guarda corre até o carro à sua direita, leva-o uns oitenta metros à frente, sai, levanta as mãos por cinco segundos, e vai dar uma volta' },
        { { 'ScarlettStopStreetCar', 'ScarlettGetStreetCars', 'ScarlettFreeStreetCar' }, 'Stand beside a street with traffic. The nearest car goes to the side of the street and stops, and twelve seconds later it goes on its way', 'Ponte al lado de una calle con tráfico. El coche más cercano va al lado de la calle y se para, y a los doce segundos sigue su camino', 'Fique ao lado de uma rua com trânsito. O carro mais próximo vai para o lado da rua e para, e doze segundos depois segue o seu caminho' },
        { { 'TaskCombatPed' }, 'Two guards fight each other, twelve meters ahead', 'Dos guardias se pelean, doce metros delante', 'Dois guardas brigam um com o outro, doze metros à frente' },
    },
}

-- Each look with its name and its side: 'server:SetEntityCoords' is not the one that the game of the player has.
AllLooks, LookOf = {}, {}
for _, group in ipairs(Groups) do
    for _, one in ipairs(Looks[group]) do
        local side = group == 'server' and 'server' or 'client'
        local look = { id = side .. ':' .. one[1][1], group = group, side = side, functions = one[1], en = one[2], es = one[3], pt = one[4] }
        AllLooks[#AllLooks + 1], LookOf[look.id] = look, look
    end
end
