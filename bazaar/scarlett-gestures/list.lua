-- Scarlett Gestures (Apache-2.0). What a character can do here: the word of /e, the group, how it is called, and the scene of the game.
-- The numbers of the scenes come from the list of Kerosene (MIT, Copyright (c) 2026 ACDevkit and the Kerosene contributors). "m" is one that only
-- men do in this game, and "f" one that only women do. "map:" is not a scene: it goes to a place of those that the city already has.
-- "two:" is for two people, with the movements of motions/, and "again" one that goes on until somebody walks.
Groups = {
    { id = 'stand', en = 'Standing', es = 'De pie' }, { id = 'sit', en = 'Sitting', es = 'Sentarse' }, { id = 'lie', en = 'Lying down', es = 'Tumbarse' },
    { id = 'lean', en = 'Leaning', es = 'Apoyarse' }, { id = 'dance', en = 'Dancing', es = 'Bailar' }, { id = 'phone', en = 'Phone and camera', es = 'Móvil y cámara' },
    { id = 'taste', en = 'Eating, drinking and smoking', es = 'Comer, beber y fumar' }, { id = 'sport', en = 'Working out', es = 'Hacer deporte' }, { id = 'together', en = 'With somebody else', es = 'Con otra persona' }, { id = 'work', en = 'Working', es = 'Trabajar' },
}
-- word, palabra, English, español, scene, who
local ALL = {
    together = {
        { 'highfive', 'chocala', 'High five', 'Chocar los cinco', 'two:highfive' }, { 'fistbump', 'punos', 'Bump fists', 'Chocar los puños', 'two:fistbump' },
        { 'handshake', 'darlamano', 'Shake hands', 'Darse la mano', 'two:handshake' }, { 'hug', 'abrazo', 'Hug', 'Abrazarse', 'two:hug' },
        { 'dancetwo', 'bailarjuntos', 'Dance together', 'Bailar juntos', 'two:dance', 'again' }, { 'shove', 'empujon', 'Push them to the ground', 'Empujar y tirar al suelo', 'two:shove' },
    },
    stand = {
        { 'handsup', 'manosarriba', 'Hands up', 'Manos arriba', 'hands' },
        { 'arms', 'brazos', 'Arms crossed', 'Brazos cruzados', 0x03F4C5C7 }, { 'gang', 'banda', 'Arms crossed, tough', 'Brazos cruzados, con chulería', 0x209CE39D, 'm' },
        { 'wait', 'esperar', 'Wait', 'Esperar', 0x27800188 }, { 'cheer', 'animar', 'Cheer', 'Animar', 0x739EC644 }, { 'flirt', 'coquetear', 'Flirt', 'Coquetear', 0x08F52994, 'f' },
        { 'tired', 'cansado', 'Catch your breath', 'Recuperar el aliento', 0xCFC20DF1 }, { 'sick', 'enfermo', 'Feel sick', 'Encontrarse mal', 0xCEAEE720 }, { 'nervous', 'nervioso', 'Nervous', 'Con nervios', 0x151CCB19 },
        { 'map', 'mapa', 'Look at a map', 'Mirar un mapa', 0xE7FE060B }, { 'binoculars', 'prismaticos', 'Look through binoculars', 'Mirar con prismáticos', 0x9DFF1839, 'm' },
        { 'read', 'leer', 'Read a magazine', 'Leer una revista', 0x45252D74 }, { 'notes', 'notas', 'Take notes', 'Tomar notas', 0x34609DAC }, { 'look', 'curiosear', 'Look at a shop window', 'Mirar un escaparate', 0x7D7D1A98 },
        { 'inspect', 'inspeccionar', 'Look closely', 'Mirar de cerca', 0xA1784D18 }, { 'kneel', 'arrodillarse', 'Kneel', 'Arrodillarse', 0x0A7E6674 }, { 'squat', 'cuclillas', 'Squat', 'En cuclillas', 0x14EF9BBA },
        { 'cower', 'encogerse', 'Cower', 'Encogerse de miedo', 0x087CD49C }, { 'ball', 'balon', 'Hold a basketball', 'Con un balón de baloncesto', 0xF37E3366, 'm' },
    },
    sit = {
        { 'seat', 'asiento', 'In the nearest free seat', 'En el asiento libre más cercano', 'map:sit' },
        { 'sit', 'sentarse', 'On the ground', 'En el suelo', 0xA1D77BBF }, { 'meditate', 'meditar', 'Meditate', 'Meditar', 0x49A7A885 }, { 'sitwall', 'sentarsepared', 'Back against the wall', 'Con la espalda en la pared', 0x928D0B65 },
        { 'sitread', 'sentarseleer', 'Read on the ground', 'Leer en el suelo', 0x407C522C }, { 'sad', 'triste', 'Sad', 'Con tristeza', 0xA7F95286, 'm' }, { 'sittired', 'agotado', 'Worn out', 'Sin fuerzas', 0xF27A5834 },
        { 'beg', 'pedir', 'Ask for money', 'Pedir limosna', 0x007211B5 }, { 'chair', 'silla', 'On a chair', 'En una silla', 0x3168E410 }, { 'bench', 'banco', 'On a bench', 'En un banco', 0xD764A948 },
        { 'steps', 'escalones', 'On the steps', 'En unos escalones', 0xC0364B35 }, { 'curb', 'bordillo', 'On the curb', 'En el bordillo', 0x780C425A }, { 'cry', 'llorar', 'Cry on the curb', 'Llorar en el bordillo', 0x88755249 },
        { 'ledge', 'borde', 'On a ledge, legs hanging', 'En un borde, con las piernas colgando', 0x8236B885 },
    },
    lie = {
        { 'lie', 'tumbarse', 'On your back', 'Boca arriba', 0xC244946D }, { 'lieleft', 'tumbarseizquierda', 'On your left side', 'Sobre el lado izquierdo', 0x6F797360 }, { 'lieright', 'tumbarsederecha', 'On your right side', 'Sobre el lado derecho', 0x26BCB2F2 },
        { 'sleep', 'dormir', 'Sleep', 'Dormir', 0xCCB80502 }, { 'passout', 'desmayarse', 'Passed out', 'Sin conocimiento', 0x25ABA0AF }, { 'sunbathe', 'sol', 'Sunbathe', 'Tomar el sol', 0xB8843E57 },
        { 'sunback', 'solespalda', 'Sunbathe, face down', 'Tomar el sol boca abajo', 0xE2BCA31D },
    },
    lean = {
        { 'rest', 'apoyo', 'In the nearest free place for it', 'En el sitio libre más cercano', 'map:lean' },
        { 'lean', 'apoyarse', 'Back against the wall', 'Con la espalda en la pared', 0xC5B2C76A }, { 'leangang', 'apoyarsebanda', 'Back against the wall, tough', 'En la pared, con chulería', 0xE1D399AD },
        { 'leanleft', 'apoyarseizquierda', 'On the left side', 'Sobre el lado izquierdo', 0x8B90CC21 }, { 'leanright', 'apoyarsederecha', 'On the right side', 'Sobre el lado derecho', 0xCFCF7AA5 },
        { 'railing', 'barandilla', 'On a railing', 'En una barandilla', 0xE947F606 }, { 'bar', 'barra', 'On the bar', 'En la barra', 0x22244739 }, { 'counter', 'mostrador', 'On a counter', 'En un mostrador', 0xE713B2CA },
        { 'leandrunk', 'mareado', 'Against the wall, drunk', 'Contra la pared, con una copa de más', 0x47C8A52B },
    },
    dance = {
        { 'dance', 'bailar', 'Hip hop', 'Hip hop', 0x2D4B22B4 }, { 'hiphop', 'hiphopfuerte', 'Hip hop, all in', 'Hip hop, a tope', 0xA9227024 }, { 'hiphopslow', 'hiphoplento', 'Hip hop, slow', 'Hip hop, lento', 0x24B4D1A8 },
        { 'sexy', 'sensual', 'Slow and close', 'Lento y pegado', 0x07A03705 }, { 'latin', 'latino', 'Latin', 'Latino', 0x562CB17D }, { 'latinslow', 'latinolento', 'Latin, slow', 'Latino, lento', 0x77B9DB1C },
        { 'rock', 'rock', 'Rock', 'Rock', 0x6BDDE801 }, { 'rockhard', 'rockfuerte', 'Rock, all in', 'Rock, a tope', 0x2FA1F412 }, { 'techno', 'tecno', 'Techno', 'Tecno', 0x7785B0CE },
        { 'technohard', 'tecnofuerte', 'Techno, all in', 'Tecno, a tope', 0xFC243571 }, { 'technohands', 'tecnomanos', 'Techno, hands in the air', 'Tecno, con las manos arriba', 0x456735B1 },
        { 'badly', 'bailarmal', 'Dance badly', 'Bailar mal', 0xEC6DDEF7, 'm' }, { 'twerk', 'perreo', 'Twerk', 'Perreo', 0xF9532E23, 'f' }, { 'dancedrunk', 'bailarmareado', 'Dance drunk', 'Bailar con una copa de más', 0x49BEC0A6, 'f' },
    },
    phone = {
        { 'phone', 'movil', 'Look at your phone', 'Mirar el móvil', 0x924F0761 }, { 'photo', 'foto', 'Take a photo', 'Hacer una foto', 0xF7356024 }, { 'selfie', 'selfi', 'Take a selfie', 'Hacerte un selfi', 0x966B6182 },
        { 'camera', 'camara', 'Take photos with a camera', 'Fotografiar con cámara', 0x7A36875A, 'm' }, { 'tablet', 'tableta', 'Use a tablet', 'Usar una tableta', 0x671519D0, 'm' }, { 'pay', 'pagar', 'Pay with your phone', 'Pagar con el móvil', 0xFED8352F },
        { 'sitphone', 'sentarsemovil', 'Phone, on the ground', 'Con el móvil, en el suelo', 0x14B8208E }, { 'leanphone', 'apoyarsemovil', 'Phone, against the wall', 'Con el móvil, en la pared', 0x289A69E5 },
    },
    taste = {
        { 'smoke', 'fumar', 'Smoke', 'Fumar', 0x53C5566F }, { 'joint', 'porro', 'Smoke a joint', 'Fumar un porro', 0xE6A22895 }, { 'smokewall', 'fumarpared', 'Smoke against the wall', 'Fumar en la pared', 0x4226A092 },
        { 'smokesit', 'fumarsuelo', 'Smoke on the ground', 'Fumar en el suelo', 0x6DD7B1BD }, { 'drink', 'beber', 'Drink', 'Beber', 0x68AA60CB }, { 'drunk', 'borracho', 'Drink too much', 'Beber de más', 0x3F43F172 },
        { 'drinkwall', 'beberpared', 'Drink against the wall', 'Beber en la pared', 0xBB02456C }, { 'drinksit', 'bebersuelo', 'Drink on the ground', 'Beber en el suelo', 0xCC094284 }, { 'toast', 'brindar', 'Toast', 'Brindar', 0x0B063999 },
        { 'eat', 'comer', 'Eat a sandwich', 'Comer un bocadillo', 0xA399EA23 }, { 'picnic', 'picnic', 'Eat on the ground', 'Comer en el suelo', 0xADC6AB66 }, { 'shake', 'batido', 'Protein shake', 'Batido de proteínas', 0x9D696A5A, 'm' },
    },
    sport = {
        { 'yoga', 'yoga', 'Yoga', 'Yoga', 0xEF7C9ECA }, { 'situps', 'abdominales', 'Sit-ups', 'Abdominales', 0x30CF8238 }, { 'burpees', 'burpees', 'Burpees', 'Burpees', 0x281E9F1E, 'm' },
        { 'stretch', 'estirar', 'Stretch', 'Estirar', 0xD9FB3C93, 'm', 0x65591ABB }, { 'curls', 'pesas', 'Lift weights', 'Levantar pesas', 0xF468EA13, 'm' }, { 'bicycle', 'bicicleta', 'Bicycle crunches', 'Abdominales en bicicleta', 0xCA0D442A, 'm' },
    },
    work = {
        { 'guard', 'guardia', 'Stand guard', 'Hacer guardia', 0xAD5C9085, 'm' }, { 'police', 'policia', 'Police officer', 'Agente de policía', 0x797321EB }, { 'clipboard', 'carpeta', 'Check a list', 'Repasar una lista', 0xD5BA327D, 'm' },
        { 'traffic', 'trafico', 'Direct traffic', 'Dirigir el tráfico', 0x04D8A3AB, 'm' }, { 'hammer', 'martillo', 'Hammer', 'Martillear', 0x9315BEAD, 'm' }, { 'drill', 'taladro', 'Drill', 'Taladrar', 0x4EDF0519, 'm' },
        { 'weld', 'soldar', 'Weld', 'Soldar', 0xE4166A86, 'm' }, { 'fix', 'arreglar', 'Fix a part', 'Arreglar una pieza', 0x87E0781F, 'm' }, { 'under', 'bajos', 'Look under a lifted car', 'Mirar los bajos de un coche', 0x2CD80E44, 'm' },
        { 'sweep', 'barrer', 'Sweep', 'Barrer', 0xD12777CE, 'm' }, { 'mop', 'fregar', 'Mop', 'Fregar', 0x2BAB131E, 'm' }, { 'clean', 'limpiar', 'Clean', 'Limpiar', 0xBAE80858 }, { 'windows', 'cristales', 'Clean windows', 'Limpiar cristales', 0x435A0DA1, 'm' },
        { 'rake', 'rastrillo', 'Rake', 'Rastrillar', 0x37B14947, 'm' }, { 'leaves', 'hojas', 'Blow the leaves', 'Soplar las hojas', 0x91CDDBB7, 'm' }, { 'hose', 'manguera', 'Water the lawn', 'Regar el césped', 0xF71F5EFF, 'm' },
        { 'plants', 'plantas', 'Water the plants', 'Regar las plantas', 0xF585EC47, 'f' }, { 'cook', 'cocinar', 'Chop vegetables', 'Cortar verdura', 0x16A3A5B3, 'm' }, { 'fish', 'pescar', 'Fish', 'Pescar', 0x9BD450A8, 'm' },
        { 'shop', 'tienda', 'Behind the counter', 'Atender una tienda', 0x42F05C9B },
    },
}

Gestures = {}
for _, group in ipairs(Groups) do
    for _, g in ipairs(ALL[group.id]) do
        local scene, other = g[5], g[7]
        local seat = type(scene) == 'string' and scene:match('^map:(%a+)$')
        local two = type(scene) == 'string' and scene:match('^two:(%a+)$')
        if two then
            if Config.together ~= false then Gestures[#Gestures + 1] = { id = g[1], es_id = g[2], group = group.id, en = g[3], es = g[4], two = 'motions/' .. two, again = g[6] == 'again' } end
        elseif not seat or Config.seats ~= false then
            Gestures[#Gestures + 1] = { id = g[1], es_id = g[2], group = group.id, en = g[3], es = g[4], scene = scene, seat = seat or nil, only = not other and g[6] or nil, other = other }
        end
    end
end
for _, mine in ipairs(Config.more or {}) do
    if type(mine) == 'table' and type(mine.id) == 'string' and (mine.scene or mine.two or mine.set and mine.clip) then Gestures[#Gestures + 1] = mine end
end
