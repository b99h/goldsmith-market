-- Goldsmith: core setup, saved data, characters and slash commands.
local addonName, ns = ...

ns.SCHEMA = 1
ns.AH_CUT = 0.95

local defaults = {
  historyDays = 7,   -- how many days of scan prices to keep
  minScans = 3,      -- fewer recorded scans than this marks a price as "new"
  maxEntries = 60,   -- hard cap of price entries kept per item
  -- Gold Plan scoring (Phase 2). Change these in SavedVariables to tune the ranking.
  dailyCap = 5,          -- units assumed sellable per day for any one craft
  effortBase = 2,        -- minutes for any craft session
  effortPerReagent = 1,  -- extra minutes per distinct reagent you have to buy or craft first
  effortSwap = 3,        -- extra minutes when reagents sit on another character
  effortPer20 = 1,       -- extra minutes per 20 crafts
  floodedDrop = 0.3,     -- latest price this far under the median flags "flooded"
  stalePriceDays = 2,    -- no recorded scan for this long flags "old price"
  staleRecipeDays = 14,  -- profession not synced for this long flags "resync"
  castDefault = 5,       -- seconds per craft when the game doesn't give a cast time
  useSalesRate = 1,
  assistantAuto = 1,     -- 1: the crafting assistant opens by itself
  -- Optional Goldsmith Helper data. Ignored when the helper isn't installed.
  useMarket = 1,         -- 1: use the helper's prices and sales estimates when present
  marketShare = 0.25,    -- share of the AH's daily sales you expect to win
  dealDrop = 0.25,       -- a reagent this far under its usual price counts as a deal
  -- Limits that hide the small stuff, in copper. 0 turns a limit off.
  minProfit = 0,         -- hide crafts that profit less than this each
  minPerHour = 0,        -- hide crafts that make less than this per hour
  minMovePrice = 0,      -- ignore price moves on items that sell under this
  minMoveAmount = 0,     -- ignore price moves smaller than this per item
  -- Cooldowns
  cdLoginList = 1,       -- 1: one chat line at login with what's ready
  cdReadyAlert = 1,      -- 1: a chat line when a cooldown comes ready
  cdShowShort = 0,       -- 1: show cooldowns under 12 hours on the Cooldowns tab
  cdTrackStudy = 1,      -- 1: track the Dedicated Study perk
}
ns.defaults = defaults

function ns.Print(msg)
  print("|cffffd100Goldsmith:|r " .. tostring(msg))
end

-- Runs a function safely; returns ok plus results, never throws.
function ns.Try(fn, ...)
  if type(fn) ~= "function" then return false end
  return pcall(fn, ...)
end

-- Formats copper as "12g 34s 56c". Handles negatives and nil.
function ns.FormatMoney(copper)
  if copper == nil then return "?" end
  local sign = ""
  if copper < 0 then sign = "-"; copper = -copper end
  copper = math.floor(copper + 0.5)
  local g = math.floor(copper / 10000)
  local s = math.floor((copper % 10000) / 100)
  local c = copper % 100
  local parts = {}
  if g > 0 then parts[#parts + 1] = g .. "|cffffd100g|r" end
  if s > 0 or g > 0 then parts[#parts + 1] = s .. "|cffc7c7cfs|r" end
  parts[#parts + 1] = c .. "|cffeda55fc|r"
  return sign .. table.concat(parts, " ")
end

-- 95 -> "1m 35s"
function ns.FormatDuration(sec)
  sec = math.floor((sec or 0) + 0.5)
  if sec < 60 then return sec .. "s" end
  local m, s = math.floor(sec / 60), sec % 60
  if s == 0 then return m .. "m" end
  return m .. "m " .. s .. "s"
end

function ns.TimeAgo(t)
  if not t then return "never" end
  local d = time() - t
  if d < 120 then return "just now" end
  if d < 7200 then return math.floor(d / 60) .. " min ago" end
  if d < 172800 then return math.floor(d / 3600) .. " hours ago" end
  return math.floor(d / 86400) .. " days ago"
end

function ns.InitDB()
  -- One time move from the old Gold Planner save. The small GoldPlanner
  -- helper folder loads that save first; we take it and clear the old copy.
  -- Only a save shaped like Gold Planner's is taken, never another addon's table of that name.
  if GoldsmithDB == nil and type(GoldPlannerDB) == "table" and type(GoldPlannerDB.characters) == "table" then
    GoldsmithDB = GoldPlannerDB
    GoldPlannerDB = nil
    ns.migrated = true
  end
  GoldsmithDB = GoldsmithDB or {}
  local db = GoldsmithDB
  db.schema = db.schema or ns.SCHEMA
  db.characters = db.characters or {}
  db.prices = db.prices or {}
  db.recipeListings = db.recipeListings or {}
  db.settings = db.settings or {}
  db.filters = db.filters or { search = "" }
  db.hidden = db.hidden or {}       -- [recipeID] = { name, output, profession, t }
  db.watchSuffixes = db.watchSuffixes or {}  -- suffixes you pin to the top yourself
  db.cdShared = db.cdShared or {}       -- [lowercased recipe name] = true or false, learned from the game
  db.cdAlerted = db.cdAlerted or {}     -- [cooldown row key] = ready time already announced
  db.knownSpells = db.knownSpells or {} -- ["Dedicated Study"] = spell ID
  for k, v in pairs(defaults) do
    if db.settings[k] == nil then db.settings[k] = v end
  end
  ns.db = db
  if (db.settingsVersion or 1) < 2 then
    if ns.MigrateCooldowns then ns.MigrateCooldowns(db) end
    db.settingsVersion = 2
  end
end

-- Characters are keyed by GUID because Forever returns a blank realm name.
function ns.GetCharacter()
  local guid = UnitGUID("player")
  if not guid then return nil end
  local chars = ns.db.characters
  local c = chars[guid]
  if not c then
    c = { professions = {} }
    chars[guid] = c
  end
  c.name = UnitName("player")
  local _, classFile = UnitClass("player")
  c.class = classFile
  c.level = UnitLevel("player")
  c.gold = GetMoney()
  c.lastLogin = time()
  return c
end

-- Reads skill lines from GetProfessions so the roster knows each profession
-- even before its window has been opened.
function ns.UpdateSkillLines()
  local c = ns.GetCharacter()
  if not c or type(GetProfessions) ~= "function" then return end
  local ok, p1, p2, arch, fish, cook = pcall(GetProfessions)
  if not ok then return end
  local seen = {}
  local indexes = { p1, p2, arch, fish, cook }
  for i = 1, 5 do
    local index = indexes[i] -- may be nil for unlearned slots, so no ipairs here
    if index then
      local ok2, name, _, rank, maxRank, _, _, skillLine = pcall(GetProfessionInfo, index)
      if ok2 and name then
        seen[name] = true
        local p = c.professions[name] or { recipes = {} }
        p.skillLevel = rank
        p.maxSkillLevel = maxRank
        p.skillLine = skillLine
        c.professions[name] = p
      end
    end
  end
  -- Drop professions this character has unlearned.
  for name in pairs(c.professions) do
    if not seen[name] then c.professions[name] = nil end
  end
end

-- Herbalism, Mining, Skinning have no recipes to sync.
local GATHERING = { [182] = true, [186] = true, [393] = true }

local function PrintCharacters()
  local any = false
  for _, c in pairs(ns.db.characters) do
    any = true
    ns.Print(string.format("%s (level %s %s), %s", c.name or "?", c.level or "?",
      c.class or "?", ns.FormatMoney(c.gold)))
    local hasProf = false
    for name, p in pairs(c.professions or {}) do
      hasProf = true
      local learned = 0
      for _, r in pairs(p.recipes or {}) do
        if r.learned then learned = learned + 1 end
      end
      if GATHERING[p.skillLine] then
        print(string.format("    %s %s/%s, gathering", name, p.skillLevel or "?", p.maxSkillLevel or "?"))
      else
        local synced = p.lastSynced and ("recipes synced " .. ns.TimeAgo(p.lastSynced))
          or "|cffff6060recipes not synced, open this profession once|r"
        print(string.format("    %s %s/%s, %d learned recipes, %s", name,
          p.skillLevel or "?", p.maxSkillLevel or "?", learned, synced))
      end
    end
    if not hasProf then print("    no professions") end
  end
  if not any then ns.Print("no characters saved yet") end
end

-- /gs check: confirms the game and Auctionator functions this addon relies on.
local function Check()
  local function yes(v) return v and "|cff40ff40yes|r" or "|cffff4040NO|r" end
  local ok, build = pcall(function() return select(4, GetBuildInfo()) end)
  ns.Print("interface version: " .. tostring(ok and build or "?"))
  local T = C_TradeSkillUI or {}
  print("  C_TradeSkillUI.GetAllRecipeIDs: " .. yes(type(T.GetAllRecipeIDs) == "function"))
  print("  C_TradeSkillUI.GetRecipeInfo: " .. yes(type(T.GetRecipeInfo) == "function"))
  print("  C_TradeSkillUI.GetRecipeSchematic: " .. yes(type(T.GetRecipeSchematic) == "function"))
  print("  C_TradeSkillUI.GetBaseProfessionInfo: " .. yes(type(T.GetBaseProfessionInfo) == "function"))
  print("  GetProfessions: " .. yes(type(GetProfessions) == "function"))
  local A = Auctionator and Auctionator.API and Auctionator.API.v1
  print("  Auctionator loaded: " .. yes(A ~= nil))
  print("  Auctionator price API: " .. yes(A and type(A.GetAuctionPriceByItemID) == "function"))
  print("  Auctionator price age API: " .. yes(A and type(A.GetAuctionAgeByItemID) == "function"))
  print("  Auctionator scan callback: " .. yes(A and type(A.RegisterForDBUpdate) == "function"))
  print("  Auctionator vendor price API: " .. yes(A and type(A.GetVendorPriceByItemID) == "function"))
  print("  Auctionator shopping list API: " .. yes(A and type(A.CreateShoppingList) == "function"))
  print("  Auctionator search string API: " .. yes(A and type(A.ConvertToSearchString) == "function"))
  local AH = C_AuctionHouse or {}
  print("  AH recipe search: " .. yes(type(AH.SendBrowseQuery) == "function" and type(AH.GetBrowseResults) == "function"))
  print("  Tooltip reader (skill needed): " .. yes(C_TooltipInfo and type(C_TooltipInfo.GetItemByID) == "function"))
  print("  Spell cast times: " .. yes((C_Spell and type(C_Spell.GetSpellInfo) == "function") or type(GetSpellInfo) == "function"))
  print("  Chart lines: " .. yes(UIParent and type(UIParent.CreateLine) == "function"))
  print("  Bottom tabs: " .. yes(type(PanelTemplates_SelectTab) == "function"))
  print("  Gold frame: " .. yes(BackdropTemplateMixin ~= nil))
  local T2 = C_TradeSkillUI or {}
  print("  Craft buttons: " .. yes(type(T2.CraftRecipe) == "function"))
  print("  Open profession button: " .. yes(type(T2.OpenTradeSkill) == "function"))
  print("  Item cooldowns: " .. yes((C_Container and type(C_Container.GetItemCooldown) == "function") or type(GetItemCooldown) == "function"))
  print("  Spell cooldowns: " .. yes((C_Spell and type(C_Spell.GetSpellCooldown) == "function") or type(GetSpellCooldown) == "function"))
  print("  Recipe cooldowns: " .. yes(type(T.GetRecipeCooldown) == "function"))
  print("  Spellbook reader: " .. yes(type(GetNumSpellTabs) == "function" and type(GetSpellBookItemName) == "function"))
  print("  AH sale mail reader: " .. yes(type(GetInboxInvoiceInfo) == "function" and type(GetInboxHeaderInfo) == "function"))
  local db = ns.db or {}
  local sales = 0
  for _, list in pairs(db.sales or {}) do sales = sales + #list end
  for _, list in pairs(db.salesByName or {}) do sales = sales + #list end
  print("  Sales tracking: " .. (db.salesSince and (sales .. " records, started " .. ns.TimeAgo(db.salesSince))
    or "starts the first time you open a mailbox"))
  print("  Goldsmith Helper market data: " .. (ns.MarketStatusText and ns.MarketStatusText() or "?"))
  if ns.SuffixStatusText then print("  Suffix names: " .. ns.SuffixStatusText()) end
  local b = ns.db and ns.db.lastBlocked
  print("  Last blocked action: " .. (b and (b.func .. ", " .. ns.TimeAgo(b.t)) or "none"))
end

-- /gs set: the settings that aren't on the Settings tab.
local HIDDEN_SETTINGS = { "effortBase", "effortPerReagent", "effortSwap", "effortPer20", "castDefault", "minScans", "staleRecipeDays", "maxEntries" }

function ns.SetHidden(key, value)
  local S = ns.db.settings
  if not key then
    ns.Print("settings not on the Settings tab. Change one with /gs set <name> <number>.")
    for _, k in ipairs(HIDDEN_SETTINGS) do
      print(string.format("    %s = %s (default %s)", k, tostring(S[k]), tostring(defaults[k])))
    end
    return
  end
  local found
  for k in pairs(defaults) do
    if k:lower() == key:lower() then found = k end
  end
  if not found then
    ns.Print("no setting called " .. key .. ". Type /gs set to see them.")
    return
  end
  local n = tonumber(value)
  if not n or n < 0 then
    ns.Print(found .. " is " .. tostring(S[found]) .. ". To change it, give a number of 0 or more.")
    return
  end
  S[found] = n
  ns.Print(found .. " is now " .. tostring(n))
  if ns.RefreshWindow then ns.RefreshWindow() end
end

SLASH_GOLDSMITH1 = "/gs"
SLASH_GOLDSMITH2 = "/goldsmith"
SlashCmdList.GOLDSMITH = function(msg)
  msg = (msg or ""):lower():match("^%s*(.-)%s*$")
  if msg == "" then
    ns.ToggleWindow()
  elseif msg == "chars" then
    PrintCharacters()
  elseif msg == "check" then
    Check()
  elseif msg == "record" then
    local n = ns.RecordPrices("manual")
    ns.Print("recorded prices for " .. n .. " items")
  elseif msg == "sync" then
    ns.SyncOpenProfession(true)
  elseif msg == "recipes" then
    ns.ShowWindow("recipes")
  elseif msg == "scanrecipes" then
    ns.ScanRecipes()
  elseif msg == "plan" then
    ns.ShowWindow("plan")
  elseif msg == "here" then
    ns.ShowWindow("char")
  elseif msg == "craft" or msg == "assistant" then
    ns.ToggleAssistant()
  elseif msg == "sales" then
    ns.PrintSales()
  elseif msg == "hidden" then
    ns.ShowWindow("hidden")
  elseif msg == "settings" or msg == "options" then
    ns.ShowWindow("settings")
  elseif msg == "cd" or msg == "cooldowns" then
    ns.ShowWindow("cooldowns")
  elseif msg == "cd list" then
    ns.PrintCooldowns()
  elseif msg == "cd reset" then
    ns.db.cdShared = {}
    ns.Print("forgot which transmutes share a cooldown. The next transmute and profession open will check again.")
  elseif msg == "set" or msg:match("^set ") then
    ns.SetHidden(msg:match("^set%s+(%S+)%s*(%S*)$"))
  elseif msg == "deals" then
    ns.ShowWindow("deals")
  elseif msg == "suffixes" then
    ns.ShowWindow("suffixes")
  elseif msg == "market" then
    ns.Print("helper market data: " .. ns.MarketStatusText())
    if ns.MarketData() then ns.PrintMarketChanges() end
  else
    ns.Print("/gs opens the window, /gs plan shows all characters, /gs here shows this character, /gs recipes shows recipes to buy, /gs hidden shows what you've hidden, /gs craft opens the crafting assistant, /gs sales lists recent sales, /gs deals and /gs suffixes show the optional helper's market views, /gs market shows what changed, /gs scanrecipes searches the AH for recipes, /gs chars lists characters, /gs check tests the APIs, /gs record saves prices now, /gs sync rereads the open profession, /gs cd shows cooldowns, /gs cd list prints them, /gs settings opens settings")
  end
end

local frame = CreateFrame("Frame")
ns.eventFrame = frame
ns.handlers = {}

function ns.On(event, fn)
  ns.handlers[event] = ns.handlers[event] or {}
  table.insert(ns.handlers[event], fn)
  -- pcall: an event missing from this client shouldn't stop the addon loading.
  pcall(frame.RegisterEvent, frame, event)
end

frame:SetScript("OnEvent", function(_, event, ...)
  for _, fn in ipairs(ns.handlers[event] or {}) do
    local ok, err = pcall(fn, ...)
    if not ok then ns.Print("error in " .. event .. ": " .. tostring(err)) end
  end
end)

ns.On("ADDON_LOADED", function(name)
  if name == addonName then ns.InitDB() end
end)

-- If the game ever blocks something, note exactly what, so it can be fixed.
local function OnBlocked(who, func)
  if who ~= addonName and who ~= "GoldPlanner" then return end
  if ns.db then ns.db.lastBlocked = { func = tostring(func), t = time() } end
  ns.Print("the game blocked |cffff8040" .. tostring(func) .. "|r. Please report this line at github.com/b99h/goldsmith-market/issues.")
end
ns.On("ADDON_ACTION_BLOCKED", OnBlocked)
ns.On("ADDON_ACTION_FORBIDDEN", OnBlocked)

ns.On("PLAYER_LOGIN", function()
  if not ns.db then ns.InitDB() end
  if ns.migrated then
    ns.Print("moved your Gold Planner history into Goldsmith. You can delete the GoldPlanner folder from AddOns whenever you like.")
    ns.migrated = nil
  end
  ns.GetCharacter()
  ns.UpdateSkillLines()
  ns.SetupPriceHooks()
end)

ns.On("PLAYER_MONEY", function()
  local c = ns.db and ns.GetCharacter()
  if c then c.gold = GetMoney() end
end)

ns.On("SKILL_LINES_CHANGED", function()
  if ns.db then ns.UpdateSkillLines() end
end)
