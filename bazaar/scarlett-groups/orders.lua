-- Scarlett Groups (Apache-2.0). What the chat shows while an order is written.
local WHO = { name = { en = 'player', es = 'jugador' }, help = { en = 'A name or a number', es = 'Un nombre o un número' }, type = 'player' }
local ORDERS = {
    { 'group', { en = 'Your group, and who is in it', es = 'Tu grupo, y quién está en él' } },
    { 'group invite', { en = 'Asks a player to join. If you have no group, it makes one', es = 'Invita a un jugador. Si no tienes grupo, lo crea' }, { WHO } },
    { 'group accept', { en = 'Joins the group that invited you', es = 'Entra en el grupo que te ha invitado' } },
    { 'group decline', { en = 'Says no to the invitation', es = 'Rechaza la invitación' } },
    { 'group leave', { en = 'Leaves the group', es = 'Sale del grupo' } },
    { 'group kick', { en = 'Takes somebody out of your group', es = 'Echa a alguien de tu grupo' }, { WHO } },
    { 'group leader', { en = 'Somebody else leads the group', es = 'Otra persona pasa a dirigir el grupo' }, { WHO } },
    { 'g', { en = 'Says something only to your group', es = 'Dice algo solo a tu grupo' }, { { name = { en = 'text', es = 'texto' } } } },
}

local function explain() for _, order in ipairs(ORDERS) do TriggerEvent('chat:describe', table.unpack(order)) end end
AddEventHandler('chat:ready', explain)  -- the chat may start after this one
explain()
