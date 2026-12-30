-- Scarlett Lab (Apache-2.0). What is looked at, in order. The words are in texts.lua, with the name of the test.
-- two: another player is needed. needs: another resource has to be running.
Tests = {
    { id = 'draw' },
    { id = 'map' },
    { id = 'page' },
    { id = 'key' },
    { id = 'car' },
    { id = 'thing' },
    { id = 'person' },
    { id = 'clothes' },
    { id = 'zone' },
    { id = 'lights' },
    { id = 'jump' },
    { id = 'apps' },
    { id = 'icons' },
    { id = 'phone' },
    { id = 'screen' },
    { id = 'picture' },
    { id = 'garage', needs = 'scarlett-garage' },
    { id = 'race', needs = 'scarlett-races' },
    { id = 'group', needs = 'scarlett-groups', two = true },
}
