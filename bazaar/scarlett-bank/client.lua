-- Scarlett Bank (Apache-2.0). The side of the player: the icon, and what the page needs to know when it opens. The rest is in kit.lua.
local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
if not Texts[language] then language = 'en' end
local words = Texts[language]

PhoneApp({ id = 'bank', label = words.app, icon = 'money', color = '#3E7D5A', bar = '#1F7A5C', order = 3, replaces = 'bank', words = words, language = language })
