-- The icon, and what the page needs to know when it opens. The rest is in kit.lua.
local language = GetPlayerLanguage()
if not Texts[language] then language = 'en' end
local words = Texts[language]

PhoneApp({ id = 'my-resource', label = words.app, icon = 'news', color = '#8A5A2B', bar = '#2E2A3B', order = 20, words = words, language = language })
