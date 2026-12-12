-- Goldsmith 0.9.8: cooldown catalog, item and spell timers, the Cooldowns
-- list, alerts, limits, price move floors, settings input and migration.
-- Every name here is made up.
local HOUR = 3600

local ARCANITE, LEGIONITE, AIR_FIRE, IRON_GOLD, MITHRIL = 17187, 99001, 17559, 11479, 11480
local MOONCLOTH = 18560

local ALCHEMY = {
  [ARCANITE]  = { name = "Transmute: Arcanite", output = 12360, reagents = { { 12359, 1 }, { 12363, 1 } } },
  [LEGIONITE] = { name = "Transmute: Legionite", output = 99100, reagents = { { 12359, 1 }, { 99101, 1 } } },
  [AIR_FIRE]  = { name = "Transmute: Air to Fire", output = 7068, reagents = { { 7069, 1 } } },
  [IRON_GOLD] = { name = "Transmute: Iron to Gold", output = 3577, reagents = { { 3575, 1 } } },
  [MITHRIL]   = { name = "Transmute: Mithril to Truesilver", output = 6037, reagents = { { 3860, 1 } } },
}

local function Prices()
  __ahPrices[12360] = 600000 -- arcanite bar
  __ahPrices[12359] = 10000  -- thorium bar
  __ahPrices[12363] = 90000  -- arcane crystal
  __ahPrices[99100] = 500000
  __ahPrices[99101] = 80000
  __ahPrices[7068] = 30000
  __ahPrices[7069] = 20000
  __ahPrices[3577] = 9000
  __ahPrices[3575] = 1000
  __ahPrices[14342] = 120000 -- mooncloth
  __ahPrices[14256] = 20000  -- felcloth stand-in
  __ahPrices[15409] = 30000  -- refined deeprock salt
  __ahPrices[8150] = 3000    -- deeprock salt
end

-- Opens the profession window and lets the delayed sync run.
local function OpenAlchemy(ns)
  __recipes = ALCHEMY
  Fire(ns, "TRADE_SKILL_SHOW")
  __RunTimers()
end

local function Recipe(ns, id)
  local c = ns.db.characters[__guid]
  return c.professions.Alchemy.recipes[id]
end

Tests = {
  { "1 catalog", function(ns)
    Login(ns)
    Prices()
    local A = ns.AssumedCooldown
    Check("arcanite 47h", A("Transmute: Arcanite") == 47 * HOUR)
    Check("legionite 47h", A("Transmute: Legionite") == 47 * HOUR)
    for _, e in ipairs({ "Air to Fire", "Fire to Earth", "Earth to Water", "Water to Air",
      "Undeath to Water", "Water to Undeath", "Life to Earth", "Earth to Life" }) do
      Check(e .. " grouped", ns.CooldownGroup({ name = "Transmute: " .. e }) == "transmute")
      Check(e .. " 23h", A("Transmute: " .. e) == 23 * HOUR)
    end
    Check("arcanite grouped", ns.CooldownGroup({ name = "Transmute: Arcanite" }) == "transmute")
    Check("legionite grouped", ns.CooldownGroup({ name = "Transmute: Legionite" }) == "transmute")
    Check("iron to gold not grouped", ns.CooldownGroup({ name = "Transmute: Iron to Gold" }) == nil)
    Check("mithril not grouped", ns.CooldownGroup({ name = "Transmute: Mithril to Truesilver" }) == nil)
    Check("iron to gold 1h", A("Transmute: Iron to Gold") == HOUR)
    Check("iron to gold short", ns.IsShortCooldown(A("Transmute: Iron to Gold")))
    Check("mooncloth 95h", A("Mooncloth") == 95 * HOUR)
    Check("mooncloth not short", not ns.IsShortCooldown(A("Mooncloth")))
    Check("plain recipe has none", A("Healing Potion") == nil)
    Check("anchored match", A("Transmute: Arcanite Deluxe") == nil)
  end },

  { "2 group cast", function(ns)
    OpenAlchemy(ns)
    local r = Recipe(ns, ARCANITE)
    Check("synced", r ~= nil and r.learned)
    Check("assumed length", r.cdLen == 47 * HOUR and r.cdSource == "assumed")
    Check("read as ready", r.cdGameLeft == 0 and r.cdCheckedAt == __now)
    local t = __now
    Fire(ns, "UNIT_SPELLCAST_SUCCEEDED", "player", nil, ARCANITE)
    Check("arcanite locked 47h", Recipe(ns, ARCANITE).cdReady == t + 47 * HOUR)
    Check("legionite locked 47h", Recipe(ns, LEGIONITE).cdReady == t + 47 * HOUR)
    Check("essence locked 47h", Recipe(ns, AIR_FIRE).cdReady == t + 47 * HOUR)
    Check("iron to gold free", Recipe(ns, IRON_GOLD).cdReady == nil)
    Check("cast remembered", ns.db.characters[__guid].lastGroupCast ~= nil)
    for _, rr in pairs(ns.db.characters[__guid].professions.Alchemy.recipes) do rr.cdReady = nil end
    ns.db.characters[__guid].lastGroupCast = nil
    Fire(ns, "UNIT_SPELLCAST_SUCCEEDED", "player", nil, AIR_FIRE)
    Check("essence sets 23h", Recipe(ns, ARCANITE).cdReady == t + 23 * HOUR)
  end },

  { "3 group learning", function(ns)
    local c = ns.db.characters[__guid]
    for _, rr in pairs(c.professions.Alchemy.recipes) do rr.cdReady = nil end
    ns.db.cdShared = {}
    Fire(ns, "UNIT_SPELLCAST_SUCCEEDED", "player", nil, ARCANITE)
    -- The game says Arcanite and Legionite are locked, Air to Fire is free.
    __recipeCd = { [ARCANITE] = 47 * HOUR - 30, [LEGIONITE] = 47 * HOUR - 40, [AIR_FIRE] = 0 }
    Fire(ns, "TRADE_SKILL_LIST_UPDATE")
    __RunTimers()
    Check("legionite shares", ns.db.cdShared["transmute: legionite"] == true)
    Check("air to fire doesn't", ns.db.cdShared["transmute: air to fire"] == false)
    Check("air to fire leaves group", ns.CooldownGroup(Recipe(ns, AIR_FIRE)) == nil)
    Check("air to fire ready again", Recipe(ns, AIR_FIRE).cdReady == nil)
    Check("check cleared", c.lastGroupCast == nil)
    -- Matching times count as shared.
    ns.db.cdShared = {}
    __recipeCd = {}
    for _, rr in pairs(c.professions.Alchemy.recipes) do rr.cdReady = nil end
    Fire(ns, "UNIT_SPELLCAST_SUCCEEDED", "player", nil, ARCANITE)
    __recipeCd = { [ARCANITE] = 47 * HOUR - 30, [LEGIONITE] = 47 * HOUR - 30, [AIR_FIRE] = 47 * HOUR - 31 }
    Fire(ns, "TRADE_SKILL_LIST_UPDATE")
    __RunTimers()
    Check("air to fire shares", ns.db.cdShared["transmute: air to fire"] == true)
    Check("game time read", Near(Recipe(ns, ARCANITE).cdReady, __now + 47 * HOUR - 30))
    -- /gs cd reset forgets it.
    SlashCmdList.GOLDSMITH("cd reset")
    Check("reset", next(ns.db.cdShared) == nil)
    __recipeCd = {}
  end },

  { "4 item cooldown", function(ns)
    __itemCd[15846] = { __session, 255600 }
    local ready, len = ns.ReadItemCooldown(15846)
    Check("about 71h out", Near(ready, __now + 255600), ready)
    Check("length from game", len == 255600)
    __itemCd[15846] = { 0, 0 }
    Check("zero reads ready", ns.ReadItemCooldown(15846) == 0)
    __itemCd[15846] = { __session, 1.5 }
    Check("global cooldown ignored", ns.ReadItemCooldown(15846) == 0)
    __itemCd[15846] = nil
  end },

  { "5 shaker eligibility", function(ns)
    local c = ns.db.characters[__guid]
    c.professions.Leatherworking = c.professions.Leatherworking or {}
    c.professions.Leatherworking.skillLevel = 260
    local function HasShaker()
      for _, row in ipairs(ns.BuildCooldownList(true)) do
        if row.guid == __guid and row.kind == "item" then return row end
      end
    end
    c.inventory = {}
    Check("no shaker, no row", HasShaker() == nil)
    c.inventory = { [15846] = 1 }
    Check("shaker and skill 260", HasShaker() ~= nil)
    c.professions.Leatherworking.skillLevel = 200
    Check("skill 200, no row", HasShaker() == nil)
    c.professions.Leatherworking.skillLevel = nil
    Check("unknown skill, no row", HasShaker() == nil)
    c.professions.Leatherworking.skillLevel = 260
    -- Using it starts the guess, then the game's own number replaces it.
    __counts[15846] = 1
    Fire(ns, "UNIT_SPELLCAST_SUCCEEDED", "player", nil, 19566)
    Check("guess right away", c.itemCooldowns[15846].ready == __now + 71 * HOUR)
    __itemCd[15846] = { __session, 255000 }
    __RunTimers()
    Check("game number after", Near(c.itemCooldowns[15846].ready, __now + 255000))
    Check("game length kept", c.itemCooldowns[15846].len == 255000 and c.itemCooldowns[15846].source == "game")
    local row = HasShaker()
    Check("shaker profit", row.bestUse.profit == 30000 * ns.AH_CUT - 3000, row.bestUse.profit)
    __itemCd[15846] = nil
  end },

  { "5b dedicated study", function(ns)
    local c = ns.db.characters[__guid]
    __spellbook = { { name = "Fireball", id = 133 }, { name = "Dedicated Study", id = 88001 } }
    ns.UpdateTimers()
    Check("spell found", ns.db.knownSpells["Dedicated Study"] == 88001)
    Check("ready", c.spellCooldowns["Dedicated Study"].ready == 0)
    Fire(ns, "UNIT_SPELLCAST_SUCCEEDED", "player", nil, 88001)
    Check("23h after cast", c.spellCooldowns["Dedicated Study"].ready == __now + 23 * HOUR)
    __RunTimers() -- game says ready again in this stub, fine
    ns.db.settings.cdTrackStudy = 0
    local found = false
    for _, row in ipairs(ns.BuildCooldownList(true)) do if row.kind == "spell" then found = true end end
    Check("setting off hides it", not found)
    ns.db.settings.cdTrackStudy = 1
    __spellbook = {}
    ns.UpdateTimers()
    Check("removed when not in book", c.spellCooldowns["Dedicated Study"] == nil)
  end },

  { "6 cooldown list", function(ns)
    local c = ns.db.characters[__guid]
    c.itemCooldowns, c.spellCooldowns, c.inventory = {}, {}, {}
    for _, rr in pairs(c.professions.Alchemy.recipes) do rr.cdReady = nil end
    -- A second alchemist whose transmute is waiting, and a tailor who never opened Tailoring since updating.
    local alt = AddCharacter(ns, "Player-1-00000002", "Testalt", {
      Alchemy = { skillLevel = 300, recipes = {
        [ARCANITE] = { name = "Transmute: Arcanite", learned = true, output = 12360, reagents = { { itemID = 12359, qty = 1 }, { itemID = 12363, qty = 1 } },
          cdLen = 47 * HOUR, cdSource = "game", cdReady = __now + 5 * HOUR },
      } },
    })
    AddCharacter(ns, "Player-1-00000003", "Testtailor", {
      Tailoring = { skillLevel = 300, recipes = {
        [MOONCLOTH] = { name = "Mooncloth", learned = true, output = 14342, reagents = { { itemID = 14256, qty = 2 } },
          cdLen = 95 * HOUR, cdSource = "assumed" },
      } },
    })
    local rows = ns.BuildCooldownList()
    local shared, byChar = 0, {}
    for _, row in ipairs(rows) do
      if row.label == "Transmute (shared)" then shared = shared + 1 end
      byChar[row.char .. ":" .. row.label] = row
    end
    Check("one shared row per alchemist", shared == 2, shared)
    local mine = byChar["Testalch:Transmute (shared)"]
    Check("best use is arcanite", mine and mine.bestUse.name == "Transmute: Arcanite", mine and mine.bestUse.name)
    Check("others listed", mine and #mine.otherUses == 2)
    Check("ready row first", rows[1] == mine)
    Check("waiting next", rows[2] == byChar["Testalt:Transmute (shared)"])
    Check("unknown last", rows[#rows] == byChar["Testtailor:Mooncloth"] and rows[#rows].ready == nil)
    Check("short hidden by default", byChar["Testalch:Transmute: Iron to Gold"] == nil)
    Check("short count", ns.cooldownShortHidden == 2, ns.cooldownShortHidden)
    ns.db.settings.cdShowShort = 1
    local found = false
    for _, row in ipairs(ns.BuildCooldownList()) do if row.label == "Transmute: Iron to Gold" then found = true end end
    Check("short shown with setting", found)
    ns.db.settings.cdShowShort = 0
    local text = ns.CooldownSummary(rows)
    Check("summary", text:find("1 cooldown ready: Testalch Transmute.", 1, true) and text:find("Next: Testalt Transmute in 5h", 1, true), text)
    ns.db.characters["Player-1-00000002"] = nil
    ns.db.characters["Player-1-00000003"] = nil
  end },

  { "7 limits", function(ns)
    local S = ns.db.settings
    S.minProfit = 10000
    Check("9999 hidden", not ns.PassesLimits({ profit = 9999 }, "plan"))
    Check("10000 kept", ns.PassesLimits({ profit = 10000 }, "plan"))
    Check("unknown profit kept", ns.PassesLimits({}, "plan"))
    Check("cooldown kept", ns.PassesLimits({ profit = 1, cooldown = HOUR }, "plan"))
    Check("char cooldown kept", ns.PassesLimits({ profit = 1, recipe = { cdLen = HOUR } }, "char"))
    Check("other tabs untouched", ns.PassesLimits({ profit = 1 }, "deals"))
    S.minProfit, S.minPerHour = 0, 10000
    Check("per hour uses perMin times 60", not ns.PassesLimits({ profit = 50000, perMin = 166 }, "plan"))
    Check("per hour passes", ns.PassesLimits({ profit = 50000, perMin = 167 }, "plan"))
    Check("recipes ignore per hour", ns.PassesLimits({ profit = 50000, perMin = 1 }, "recipes"))
    S.minPerHour = 0
  end },

  { "8 footer count", function(ns)
    ns.db.settings.minProfit = 10000
    local list = { { name = "A", profit = 20000 }, { name = "B", profit = 500 }, { name = "C", profit = 900 } }
    local out, total, limited = ns.FilterList(list, "plan")
    Check("shown", #out == 1)
    Check("total", total == 3)
    Check("limited", limited == 2)
    ns.db.settings.minProfit = 0
  end },

  { "9 price moves", function(ns)
    local S = ns.db.settings
    local c = ns.db.characters[__guid]
    c.professions.Cooking = { recipes = { [500] = { name = "Test Feast", learned = true, output = 900,
      reagents = { { itemID = 901, qty = 1 }, { itemID = 902, qty = 1 }, { itemID = 903, qty = 1 } } } } }
    -- min, med, qty, auctions, m3, m7, m14, m30, soldPerDay, days, avgQty
    GoldsmithMarket = { t = __now, items = {
      [901] = "90,90,10,10,80,80,80,80,1,5,1",                     -- 60c to 90c, juice style
      [902] = "30000,30000,10,10,20000,20000,20000,20000,1,5,1",   -- 50s to 3g
      [903] = "100,150,10,10,200,200,200,200,1,5,1",               -- listed at half its usual 2s
    } }
    ns.db.marketSnap = { t = __now - 3600, med = { [901] = 60, [902] = 5000 } }
    local function Moved(id)
      for _, m in ipairs(ns.MarketChanges(10)) do if m.itemID == id then return true end end
      return false
    end
    Check("both move with no floor", Moved(901) and Moved(902))
    S.minMovePrice = 10000
    Check("cheap one dropped by price floor", not Moved(901))
    Check("50s to 3g kept", Moved(902))
    S.minMovePrice, S.minMoveAmount = 0, 5000
    Check("cheap one dropped by amount", not Moved(901))
    Check("big one kept by amount", Moved(902))
    S.minMoveAmount = 0
    local function Dealt(id)
      for _, d in ipairs(ns.BuildDeals()) do if d.itemID == id then return true end end
      return false
    end
    Check("deal with no floor", Dealt(903))
    S.minMovePrice = 10000
    Check("deal under floor dropped", not Dealt(903))
    S.minMovePrice, S.minMoveAmount = 0, 500
    Check("saving under 5s dropped", not Dealt(903))
    S.minMoveAmount = 0
  end },

  { "10 momentum", function(ns)
    local S = ns.db.settings
    -- Price history so the week median exists: cheap item now 2x, dear item now flat.
    ns.db.prices[3001] = { { t = __now - 86400, p = 50 }, { t = __now - 2 * 86400, p = 50 } }
    ns.db.prices[3002] = { { t = __now - 86400, p = 100000 }, { t = __now - 2 * 86400, p = 100000 } }
    __ahPrices[3001], __ahPrices[3002] = 100, 100000
    local plan = { { output = 3001 }, { output = 3002 } }
    local sum, n = ns.Momentum(plan)
    Check("both counted", n == 2, n)
    S.minMovePrice = 10000
    sum, n = ns.Momentum(plan)
    Check("cheap one left out", n == 1 and Near(sum, 0, 0.001), n)
    S.minMovePrice = 0
  end },

  { "11 settings input", function(ns)
    local gold = { key = "minProfit", mult = 10000, min = 0, max = 100000, money = true }
    local silver = { key = "minMoveAmount", mult = 100, min = 0, max = 10000000, money = true }
    local pct = { key = "dealDrop", mult = 0.01, min = 0, max = 100 }
    local cap = { key = "dailyCap", min = 1, max = 100 }
    Check("1.5 gold", ns.SettingFromText(gold, "1.5") == 15000)
    Check("50 silver", ns.SettingFromText(silver, "50") == 5000)
    Check("shown back", ns.SettingToText(gold, 15000) == "1.5" and ns.SettingToText(silver, 5000) == "50")
    Check("30 percent", Near(ns.SettingFromText(pct, "30"), 0.3, 1e-9))
    Check("percent shown", ns.SettingToText(pct, 0.25) == "25")
    Check("letters rejected", ns.SettingFromText(gold, "abc") == nil)
    Check("negative rejected", ns.SettingFromText(gold, "-1") == nil)
    Check("empty rejected", ns.SettingFromText(gold, "") == nil)
    Check("over max rejected", ns.SettingFromText(cap, "101") == nil)
    Check("under min rejected", ns.SettingFromText(cap, "0") == nil)
    local count = 0
    for _, sec in ipairs(ns.SETTINGS_SECTIONS) do count = count + #sec.fields end
    Check("17 settings on the tab", count == 17, count)
    for _, sec in ipairs(ns.SETTINGS_SECTIONS) do
      for _, f in ipairs(sec.fields) do
        Check(f.key .. " has a default", ns.defaults[f.key] ~= nil)
        Check(f.key .. " has help", type(f.help) == "string" and #f.help > 10)
      end
    end
  end },

  { "12 migration", function(ns)
    GoldsmithDB = {
      settings = { dailyCap = 7, dealDrop = 0.4 },
      characters = { ["Player-1-00000009"] = { name = "Testold", professions = { Alchemy = { recipes = {
        [IRON_GOLD] = { name = "Transmute: Iron to Gold", learned = true, cdLen = 2 * 86400, cdSource = "assumed",
          cdGroup = "transmute", cdReady = __now + 40 * HOUR },
        [ARCANITE] = { name = "Transmute: Arcanite", learned = true, cdLen = 2 * 86400, cdSource = "assumed",
          cdGroup = "transmute", cdReady = __now + 40 * HOUR },
        [MOONCLOTH] = { name = "Mooncloth", learned = true, cdLen = 4 * 86400, cdSource = "seen", cdReady = __now + 10 * HOUR },
        [MITHRIL] = { name = "Transmute: Mithril to Truesilver", learned = true, cdLen = HOUR, cdSource = "game",
          cdGroup = "transmute", cdReady = __now + 40 * HOUR },
      } } } } },
    }
    ns.InitDB()
    local rs = ns.db.characters["Player-1-00000009"].professions.Alchemy.recipes
    Check("iron to gold freed", rs[IRON_GOLD].cdReady == nil)
    Check("iron to gold 1h", rs[IRON_GOLD].cdLen == HOUR and rs[IRON_GOLD].cdGroup == nil)
    Check("arcanite timer kept", rs[ARCANITE].cdReady == __now + 40 * HOUR)
    Check("arcanite length fixed", rs[ARCANITE].cdLen == 47 * HOUR)
    Check("seen timer untouched", rs[MOONCLOTH].cdReady == __now + 10 * HOUR and rs[MOONCLOTH].cdLen == 4 * 86400)
    Check("game length mithril freed", rs[MITHRIL].cdReady == nil and rs[MITHRIL].cdGroup == nil and rs[MITHRIL].cdLen == HOUR)
    Check("old keys kept", ns.db.settings.dailyCap == 7 and ns.db.settings.dealDrop == 0.4)
    Check("new keys filled", ns.db.settings.minProfit == 0 and ns.db.settings.cdLoginList == 1)
    Check("version marked", ns.db.settingsVersion == 2)
    Check("new tables", type(ns.db.cdShared) == "table" and type(ns.db.cdAlerted) == "table" and type(ns.db.knownSpells) == "table")
    -- Runs once only.
    rs[IRON_GOLD].cdReady = __now + 40 * HOUR
    ns.InitDB()
    Check("migration runs once", rs[IRON_GOLD].cdReady == __now + 40 * HOUR)
  end },

  { "13 alerts", function(ns)
    GoldsmithDB = nil
    ns.InitDB()
    ns.GetCharacter()
    AddCharacter(ns, "Player-1-00000004", "Testtailor", {
      Tailoring = { skillLevel = 300, recipes = {
        [MOONCLOTH] = { name = "Mooncloth", learned = true, output = 14342, reagents = {},
          cdLen = 95 * HOUR, cdSource = "game", cdReady = __now + 60 },
      } },
    })
    NewChat()
    ns.CheckCooldownAlerts()
    Check("nothing while waiting", NewChat() == "")
    __now = __now + 120
    ns.CheckCooldownAlerts()
    local chat = NewChat()
    Check("prints once ready", chat:find("Testtailor's Mooncloth is ready.", 1, true), chat)
    Check("sound played", (__played or 0) >= 1)
    ns.CheckCooldownAlerts()
    Check("no repeat", NewChat() == "")
    -- Used again: the old record clears and it can alert next time.
    local r = ns.db.characters["Player-1-00000004"].professions.Tailoring.recipes[MOONCLOTH]
    r.cdReady = __now + 60
    ns.CheckCooldownAlerts()
    Check("record cleared on reuse", ns.db.cdAlerted["Player-1-00000004:" .. MOONCLOTH] == nil)
    __now = __now + 120
    ns.CheckCooldownAlerts()
    Check("alerts again next time", NewChat():find("is ready", 1, true))
    -- Turned off: no line.
    r.cdReady = __now + 60
    ns.CheckCooldownAlerts()
    ns.db.settings.cdReadyAlert = 0
    __now = __now + 120
    ns.CheckCooldownAlerts()
    Check("setting off is quiet", NewChat() == "")
    ns.db.settings.cdReadyAlert = 1
    -- Login line.
    local text = ns.CooldownSummary(nil, true)
    Check("login line", text and text:find("1 cooldown ready: Testtailor Mooncloth.", 1, true), text)
    r.cdReady = __now + 20 * HOUR
    Check("quiet when nothing soon", ns.CooldownSummary(nil, true) == nil)
    SlashCmdList.GOLDSMITH("cd list")
    Check("cd list prints", NewChat():find("Testtailor: Mooncloth in 20h", 1, true))
  end },

  { "14 window", function(ns)
    Prices()
    for _, view in ipairs({ "plan", "recipes", "char", "cooldowns", "deals", "suffixes", "hidden", "settings", "plan" }) do
      local ok, err = pcall(ns.ShowWindow, view)
      Check("opens " .. view, ok, err)
    end
    SlashCmdList.GOLDSMITH("settings")
    SlashCmdList.GOLDSMITH("cd")
    local ok, err = pcall(ns.ShowSettings)
    Check("ShowSettings still works", ok, err)
    SlashCmdList.GOLDSMITH("set")
    SlashCmdList.GOLDSMITH("set effortbase 4")
    Check("/gs set changes a hidden one", ns.db.settings.effortBase == 4)
    SlashCmdList.GOLDSMITH("set nonsense 4")
    Check("/gs set rejects unknown", ns.db.settings.nonsense == nil)
    ok, err = pcall(SlashCmdList.GOLDSMITH, "check")
    Check("/gs check runs", ok, err)
    Check("check shows item cooldowns", NewChat():find("Item cooldowns", 1, true))
  end },

  { "15 game ready wins, shared detail", function(ns)
    __recipeCd = {}
    OpenAlchemy(ns)
    -- A stale long timer on a short transmute, and the game says it's ready.
    Recipe(ns, IRON_GOLD).cdReady = __now + 40 * HOUR
    OpenAlchemy(ns)
    Check("game ready beats old timer", Recipe(ns, IRON_GOLD).cdReady == nil, Recipe(ns, IRON_GOLD).cdReady)
    -- A cast a moment ago stays, even before the game's timer shows it.
    local t = __now
    Fire(ns, "UNIT_SPELLCAST_SUCCEEDED", "player", nil, ARCANITE)
    OpenAlchemy(ns)
    Check("fresh cast kept", Recipe(ns, ARCANITE).cdReady == t + 47 * HOUR, Recipe(ns, ARCANITE).cdReady)
    -- The detail panel for a shared transmute row.
    -- The tailor goes, so the shared transmute is the only row and gets selected.
    ns.db.characters["Player-1-00000004"] = nil
    local rows = ns.BuildCooldownList()
    Check("only the shared row", #rows == 1 and rows[1].members and #rows[1].members > 1, #rows)
    local ok, err = pcall(ns.ShowWindow, "cooldowns")
    Check("cooldowns tab with a shared row", ok, err)
  end },
}
