-- Scarlett Lab (Apache-2.0). What is looked at, in order. The words are in texts.lua, with the name of the test.
-- two: another player is needed. needs: another resource has to be running.
-- functions: what is seen to work when somebody says yes.
Tests = {
    { id = 'draw', functions = { 'DrawVimpRect', 'DrawVimpText' } },
    { id = 'map', functions = { 'AddBlipForCoord', 'AddBlipForRadius', 'SetBlipSprite', 'SetBlipColour', 'SetBlipRoute', 'BeginTextCommandSetBlipName', 'EndTextCommandSetBlipName' } },
    { id = 'page', functions = { 'SendNUIMessage', 'SetNuiFocus' } },
    { id = 'key', functions = { 'RegisterKeyMapping' } },
    { id = 'car' },
    { id = 'thing' },
    { id = 'person' },
    { id = 'clothes', functions = { 'SetPlayerOutfit', 'GetPlayerOutfit' } },
    { id = 'zone', functions = { 'CreateColshapeSphere' } },
    { id = 'lights' },
    { id = 'jump' },
    { id = 'apps', functions = { 'ScarlettPhoneAdd' } },
    { id = 'icons', functions = { 'ScarlettPhoneHide', 'ScarlettPhoneLock' } },
    { id = 'phone' },
    { id = 'screen' },
    { id = 'picture' },
    { id = 'ground', functions = { 'DrawMarker', 'CreateCheckpoint' } },
    { id = 'notice', functions = { 'ScarlettGameNotice' } },
    { id = 'gesture', functions = { 'TaskStartScenarioInPlaceHash', 'ScarlettPlayClip' } },
    { id = 'garage', needs = 'scarlett-garage' },
    { id = 'race', needs = 'scarlett-races' },
    { id = 'group', needs = 'scarlett-groups', two = true },
}
