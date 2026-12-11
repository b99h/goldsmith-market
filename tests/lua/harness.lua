-- Stand-ins for the game API, so the addon can load and run outside the game.
-- Only what Goldsmith touches is here. Unknown frame methods do nothing.
local printed = {}
print = function(...)
  local t = {}
  for i = 1, select("#", ...) do t[#t + 1] = tostring(select(i, ...)) end
  printed[#printed + 1] = table.concat(t, " ")
end
__printed = printed

-- Clocks the tests can move: wall clock for time(), session clock for GetTime().
__now = 1800000000
__session = 1000
time = function() return __now end
date = function(fmt, t) return os.date(fmt, t or __now) end
GetTime = function() return __session end

-- Timers wait in a queue until the test runs them.
__timers = {}
local function Queue(delay, fn, ticker)
  local t = { delay = delay, fn = fn, ticker = ticker }
  function t.Cancel(self) self.cancelled = true end
  __timers[#__timers + 1] = t
  return t
end
C_Timer = {
  After = function(delay, fn) Queue(delay, fn) end,
  NewTimer = function(delay, fn) return Queue(delay, fn) end,
  NewTicker = function(delay, fn) return Queue(delay, fn, true) end,
}
-- Runs every queued one-shot timer (and each ticker once).
function __RunTimers()
  local list = __timers
  __timers = {}
  for _, t in ipairs(list) do
    if not t.cancelled then
      t.fn(t)
      if t.ticker then __timers[#__timers + 1] = t end
    end
  end
end

local function NewObj()
  local o = { _shown = true, _text = nil, _checked = false }
  return setmetatable(o, { __index = function(t, k)
    if k == "IsShown" then return function(self) return self._shown end end
    if k == "Show" then return function(self) self._shown = true end end
    if k == "Hide" then return function(self) self._shown = false end end
    if k == "SetShown" then return function(self, v) self._shown = v and true or false end end
    if k == "SetText" then return function(self, v) self._text = v end end
    if k == "GetText" then return function(self) return self._text end end
    if k == "SetChecked" then return function(self, v) self._checked = v and true or false end end
    if k == "GetChecked" then return function(self) return self._checked end end
    if k == "HasFocus" then return function() return false end end
    if k == "SetScript" then return function(self, ev, fn) rawset(self, "_script_" .. ev, fn) end end
    if k == "HookScript" then return function(self, ev, fn) rawset(self, "_hook_" .. ev, fn) end end
    if k == "GetScript" then return function(self, ev) return rawget(self, "_script_" .. ev) end end
    if k == "RegisterEvent" then return function(self, ev) self._events = self._events or {}; self._events[ev] = true end end
    if k == "CreateFontString" or k == "CreateTexture" or k == "CreateLine" then return function() return NewObj() end end
    return function() end
  end })
end
__NewObj = NewObj
CreateFrame = function() return NewObj() end
UIParent = NewObj()
GameTooltip = NewObj()
UISpecialFrames = {}
SlashCmdList = {}
StaticPopupDialogs = {}
StaticPopup_Show = function(name) __lastPopup = name end
SOUNDKIT = { TELL_MESSAGE = 3081 }
PlaySound = function() __played = (__played or 0) + 1 end

GetBuildInfo = function() return "1.60.1", "70009", "Nov 2026", 16001 end
__guid = "Player-1-00000001"
__name = "Testalch"
UnitGUID = function() return __guid end
UnitName = function() return __name end
UnitClass = function() return "Mage", "MAGE" end
UnitLevel = function() return 60 end
UnitFactionGroup = function() return "Alliance" end
GetMoney = function() return 1234567 end
GetLocale = function() return "enUS" end

-- Professions for the logged in test character.
__profs = { { "Alchemy", 171, 300, 300 }, { "Leatherworking", 165, 260, 300 } }
GetProfessions = function() return 1, 2 end
GetProfessionInfo = function(i)
  local p = __profs[i]
  if not p then return nil end
  return p[1], nil, p[3], p[4], 0, 0, p[2], 0
end

-- Item counts and cooldowns.
__counts = {}
GetItemCount = function(id) return __counts[id] or 0 end
__itemCd = {}
GetItemCooldown = function(id)
  local c = __itemCd[id]
  if not c then return 0, 0, 1 end
  return c[1], c[2], 1
end
GetItemSpell = function(id) if id == 15846 then return "Salt Shaker", 19566 end end

-- Spellbook with one tab.
__spellbook = {}
GetNumSpellTabs = function() return 1 end
GetSpellTabInfo = function() return "General", nil, 0, #__spellbook end
GetSpellBookItemName = function(i) return __spellbook[i] and __spellbook[i].name end
GetSpellBookItemInfo = function(i) return "SPELL", __spellbook[i] and __spellbook[i].id end
__spellCd = {}
GetSpellCooldown = function(id)
  local c = __spellCd[id]
  if not c then return 0, 0, 1 end
  return c[1], c[2], 1
end

-- Profession window: recipes and their cooldowns, set by each test.
__recipes = {}
__recipeCd = {}
C_TradeSkillUI = {
  GetBaseProfessionInfo = function() return { professionName = __openProf or "Alchemy", skillLevel = 300, maxSkillLevel = 300 } end,
  GetAllRecipeIDs = function()
    local ids = {}
    for id in pairs(__recipes) do ids[#ids + 1] = id end
    table.sort(ids)
    return ids
  end,
  GetRecipeInfo = function(id)
    local r = __recipes[id]
    return r and { name = r.name, learned = r.learned ~= false } or nil
  end,
  GetRecipeSchematic = function(id)
    local r = __recipes[id]
    if not r then return nil end
    local slots = {}
    for _, rg in ipairs(r.reagents or {}) do
      slots[#slots + 1] = { required = true, quantityRequired = rg[2], reagents = { { itemID = rg[1] } } }
    end
    return { outputItemID = r.output, quantityMin = 1, quantityMax = 1, reagentSlotSchematics = slots }
  end,
  GetRecipeCooldown = function(id)
    local left = __recipeCd[id]
    return left or 0, false, 0, 0
  end,
}

-- Auctionator prices.
__ahPrices = {}
Auctionator = { API = { v1 = {
  GetAuctionPriceByItemID = function(caller, id) return __ahPrices[id] end,
  GetAuctionAgeByItemID = function() return 0 end,
  RegisterForDBUpdate = function() end,
} } }
