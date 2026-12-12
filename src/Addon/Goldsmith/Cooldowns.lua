-- Goldsmith: crafting cooldowns (Mooncloth, transmutes, the Salt Shaker and the like).
-- A cooldown craft can only be made once per cooldown by each character who
-- knows it, so the plan counts it that way instead of "crafts per day".
-- The long transmutes share one cooldown, so a character gets one of them, total.
local addonName, ns = ...

local HOUR, DAY = 3600, 86400
local SHORT = 12 * HOUR   -- under this a cooldown counts as short
ns.SHORT_COOLDOWN = SHORT

-- Every cooldown Goldsmith knows on Forever.
-- kind: "recipe" (read from the profession), "item" (an item you use), "spell" (a spell you cast)
-- len: seconds, used only until the game tells us the real length
-- group: recipes that share one timer
-- short: true when under 12 hours; hidden unless "Show short cooldowns" is on
-- Any other recipe the game reports with a cooldown is tracked too; this list
-- only adds names, groups and lengths to use before the game has said.
local CATALOG = {
  { kind = "recipe", match = "^transmute: arcanite$",              len = 47 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: legionite$",             len = 47 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: air to fire$",           len = 23 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: fire to earth$",         len = 23 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: earth to water$",        len = 23 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: water to air$",          len = 23 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: undeath to water$",      len = 23 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: water to undeath$",      len = 23 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: life to earth$",         len = 23 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: earth to life$",         len = 23 * HOUR, group = "transmute" },
  { kind = "recipe", match = "^transmute: iron to gold$",          len = 1 * HOUR, short = true },
  { kind = "recipe", match = "^transmute: mithril to truesilver$", len = 1 * HOUR, short = true },
  { kind = "recipe", match = "^elemental fire$",                   len = 10 * 60, short = true },
  { kind = "recipe", match = "^refined scale of onyxia$",          len = 2 * HOUR, short = true },
  { kind = "recipe", match = "^mooncloth$",                        len = 95 * HOUR },
  { kind = "item",   itemID = 15846, name = "Salt Shaker",         len = 71 * HOUR,
    needs = { skill = "Leatherworking", rank = 250 }, input = 8150, output = 15409 },
  { kind = "spell",  name = "Dedicated Study",                     len = 23 * HOUR, setting = "cdTrackStudy" },
}
ns.COOLDOWN_CATALOG = CATALOG

local GROUP_LABEL = { transmute = "Transmute" }

local function CatalogRecipe(name)
  local n = (name or ""):lower()
  for _, a in ipairs(CATALOG) do
    if a.kind == "recipe" and n:find(a.match) then return a end
  end
  return nil
end

-- Items in the catalog, so the inventory counts them on every character.
function ns.CooldownItems()
  local ids = {}
  for _, a in ipairs(CATALOG) do
    if a.kind == "item" then ids[#ids + 1] = a.itemID end
  end
  return ids
end

function ns.AssumedCooldown(name)
  local a = CatalogRecipe(name)
  return a and a.len or nil
end

-- Group name for recipes that share a cooldown. The game can overrule the
-- catalog: once a cast shows a member keeps its own timer, it leaves the group.
function ns.CooldownGroup(r)
  if not r or not r.name then return nil end
  local a = CatalogRecipe(r.name)
  if not a or not a.group then return nil end
  local shared = ns.db and ns.db.cdShared
  if shared and shared[r.name:lower()] == false then return nil end
  return a.group
end

function ns.IsShortCooldown(len)
  return len ~= nil and len < SHORT
end

-- Reads a recipe's cooldown while its profession window is open. `old` is
-- the same recipe from the last sync, so a timer seen before is kept.
function ns.ReadCooldown(recipeID, r, old)
  local now = time()
  local len, source
  if old and old.cdLen and old.cdSource ~= "assumed" then len, source = old.cdLen, old.cdSource end
  r.cdGameLeft = nil

  if type(GetSpellBaseCooldown) == "function" then
    local ok, ms = pcall(GetSpellBaseCooldown, recipeID)
    if ok and type(ms) == "number" and ms >= 60000 then
      len, source = ms / 1000, "game"
    end
  end

  local T = C_TradeSkillUI
  if T and type(T.GetRecipeCooldown) == "function" then
    local ok, remaining, isDay, _, maxCharges = pcall(T.GetRecipeCooldown, recipeID)
    if ok then
      if type(remaining) == "number" then
        r.cdGameLeft = math.max(0, remaining)
        r.cdCheckedAt = now
      end
      if type(remaining) == "number" and remaining > 0 then
        r.cdReady = now + remaining
        -- The timer right after crafting is the cooldown, rounded up to the hour.
        local seen = math.ceil(remaining / HOUR) * HOUR
        if source ~= "game" and (not len or seen > len) then len, source = seen, "seen" end
      end
      if isDay and not len then len, source = DAY, "game" end
      if type(maxCharges) == "number" and maxCharges > 0 then r.cdCharges = maxCharges end
    end
  end

  -- Keep a ready time from the last sync if it's still in the future, unless the
  -- game just said it's ready. A cast in the last 2 minutes is kept anyway, since
  -- the game's timer can lag the cast by a moment.
  if not r.cdReady and old and old.cdReady and old.cdReady > now then
    local left = old.cdReady - now
    local fresh = old.cdLen and left > old.cdLen - 120 and left <= old.cdLen + 60
    if r.cdGameLeft == nil or fresh then r.cdReady = old.cdReady end
  end
  if not r.cdCheckedAt and old then r.cdCheckedAt = old.cdCheckedAt end

  if not len then
    local a = CatalogRecipe(r.name)
    if a then len, source = a.len, "assumed" end
  end
  r.cdLen, r.cdSource = len, source
  r.cdGroup = len and ns.CooldownGroup(r) or nil
end

-- Called after a profession sync. When the last grouped cast was on a recipe
-- in this sync, the game's own timers show which members really share it.
function ns.LearnCooldownGroup(c, recipes)
  local cast = c and c.lastGroupCast
  if not cast or not recipes then return end
  local castRecipe = recipes[cast.recipeID]
  if not castRecipe then return end
  c.lastGroupCast = nil
  local castLeft = castRecipe.cdGameLeft
  if not castLeft or castLeft <= 0 then return end -- nothing left to compare with
  ns.db.cdShared = ns.db.cdShared or {}
  for id, r in pairs(recipes) do
    if id ~= cast.recipeID and r.learned and r.name and r.cdGameLeft then
      local a = CatalogRecipe(r.name)
      if a and a.group == cast.group then
        if math.abs(r.cdGameLeft - castLeft) <= 120 then
          ns.db.cdShared[r.name:lower()] = true
        elseif r.cdGameLeft == 0 then
          ns.db.cdShared[r.name:lower()] = false
          r.cdReady, r.cdGroup = nil, nil
        end
      end
    end
  end
end

-- "4d", "1d 6h", "14h", "6h 12m", "20m"
function ns.FormatCooldown(sec)
  sec = math.max(0, sec or 0)
  if sec >= DAY then
    local d, h = math.floor(sec / DAY), math.floor((sec % DAY) / HOUR + 0.5)
    if h == 24 then d, h = d + 1, 0 end
    return h > 0 and (d .. "d " .. h .. "h") or (d .. "d")
  end
  if sec >= HOUR then
    local h, m = math.floor(sec / HOUR), math.floor((sec % HOUR) / 60 + 0.5)
    if m == 60 then h, m = h + 1, 0 end
    if h < 12 and m > 0 then return h .. "h " .. m .. "m" end
    return math.floor(sec / HOUR + 0.5) .. "h"
  end
  return math.max(1, math.floor(sec / 60 + 0.5)) .. "m"
end

-- Seconds until this character can craft it again; 0 when ready.
function ns.CooldownLeft(r)
  if not r or not r.cdReady then return 0 end
  return math.max(0, r.cdReady - time())
end

local SOURCE_TEXT = { game = "from the game", seen = "from your last craft", assumed = "assumed until you craft one" }
function ns.CooldownSourceText(r)
  return SOURCE_TEXT[r and (r.cdSource or r.source)] or ""
end

-- 0.9.7 put Iron to Gold and Mithril to Truesilver on the 2 day transmute
-- timer. Clears those guessed timers so the hourly transmutes are free again.
function ns.MigrateCooldowns(db)
  local now = time()
  for _, c in pairs(db.characters or {}) do
    for _, p in pairs(c.professions or {}) do
      for _, r in pairs(p.recipes or {}) do
        if r.cdSource == "assumed" then
          local a = CatalogRecipe(r.name)
          if not a then
            r.cdLen, r.cdSource, r.cdReady, r.cdGroup = nil, nil, nil, nil
          else
            if not a.group and r.cdReady and r.cdReady - now > a.len then r.cdReady = nil end
            r.cdLen, r.cdGroup = a.len, a.group
          end
        elseif r.cdGroup and not (CatalogRecipe(r.name) or {}).group then
          -- A length read from the game, but the group cast gave it the long timer.
          r.cdGroup = nil
          if r.cdReady and r.cdLen and r.cdReady - now > r.cdLen then r.cdReady = nil end
        end
      end
    end
  end
end

-- Item and spell timers -----------------------------------------------------

-- Converts the game's start and duration (session clock) to a ready time.
local function ReadyFrom(start, duration)
  if type(start) ~= "number" or type(duration) ~= "number" then return nil end
  if start > 0 and duration > 1.5 then -- ignore the global cooldown
    local now = type(GetTime) == "function" and GetTime() or 0
    return time() + math.max(0, start + duration - now), duration
  end
  return 0, nil -- ready
end

local function ReadItemCooldown(itemID)
  local f = (C_Container and C_Container.GetItemCooldown) or GetItemCooldown
  if type(f) ~= "function" then return nil end
  local ok, start, duration = pcall(f, itemID)
  if not ok then return nil end
  return ReadyFrom(start, duration)
end
ns.ReadItemCooldown = ReadItemCooldown

local function ReadSpellCooldown(spellID)
  if C_Spell and type(C_Spell.GetSpellCooldown) == "function" then
    local ok, info = pcall(C_Spell.GetSpellCooldown, spellID)
    if ok and type(info) == "table" then return ReadyFrom(info.startTime, info.duration) end
  end
  if type(GetSpellCooldown) == "function" then
    local ok, start, duration = pcall(GetSpellCooldown, spellID)
    if ok then return ReadyFrom(start, duration) end
  end
  return nil
end
ns.ReadSpellCooldown = ReadSpellCooldown

-- The spell an item casts when used, so its use can be seen as it happens.
local itemSpells = {}
local function ItemSpellID(itemID)
  if itemSpells[itemID] then return itemSpells[itemID] end
  local f = (C_Item and C_Item.GetItemSpell) or GetItemSpell
  if type(f) == "function" then
    local ok, _, spellID = pcall(f, itemID)
    if ok and type(spellID) == "number" then
      itemSpells[itemID] = spellID
      return spellID
    end
  end
  return nil -- not loaded yet, so it's asked again next time
end

-- Finds a spell by name in this character's spellbook. Returns its spell ID.
local function FindSpell(name)
  if type(GetNumSpellTabs) ~= "function" or type(GetSpellTabInfo) ~= "function"
    or type(GetSpellBookItemName) ~= "function" then return nil end
  local book = BOOKTYPE_SPELL or "spell"
  local okTabs, tabs = pcall(GetNumSpellTabs)
  if not okTabs or type(tabs) ~= "number" then return nil end
  for tab = 1, tabs do
    local ok, _, _, offset, count = pcall(GetSpellTabInfo, tab)
    if ok and type(offset) == "number" and type(count) == "number" then
      for i = offset + 1, offset + count do
        local okName, spellName = pcall(GetSpellBookItemName, i, book)
        if okName and spellName == name then
          if type(GetSpellBookItemInfo) == "function" then
            local okInfo, _, spellID = pcall(GetSpellBookItemInfo, i, book)
            if okInfo and type(spellID) == "number" then return spellID end
          end
          if type(GetSpellInfo) == "function" then
            local okId, _, _, _, _, _, _, spellID = pcall(GetSpellInfo, name)
            if okId and type(spellID) == "number" then return spellID end
          end
        end
      end
    end
  end
  return nil
end
ns.FindSpellByName = FindSpell

local function SkillLevel(c, profession)
  local p = c.professions and c.professions[profession]
  return p and p.skillLevel or nil
end

-- Reads every catalog item and spell timer for the character logged in.
function ns.UpdateTimers()
  if not ns.db then return end
  local c = ns.GetCharacter()
  if not c then return end
  local S = ns.db.settings
  for _, a in ipairs(CATALOG) do
    if a.kind == "item" then
      c.itemCooldowns = c.itemCooldowns or {}
      if ns.CountItem(a.itemID, true) > 0 then
        local ready, len = ReadItemCooldown(a.itemID)
        if ready then
          local rec = c.itemCooldowns[a.itemID] or {}
          rec.ready, rec.t = ready, time()
          if len then rec.len, rec.source = len, "game" end
          rec.len = rec.len or a.len
          rec.source = rec.source or "assumed"
          c.itemCooldowns[a.itemID] = rec
        end
      end
    elseif a.kind == "spell" and (not a.setting or (S[a.setting] or 0) ~= 0) then
      ns.db.knownSpells = ns.db.knownSpells or {}
      c.spellCooldowns = c.spellCooldowns or {}
      local spellID = FindSpell(a.name)
      if spellID then
        ns.db.knownSpells[a.name] = spellID
        local ready, len = ReadSpellCooldown(spellID)
        local rec = c.spellCooldowns[a.name] or {}
        rec.spellID = spellID
        if ready then
          rec.ready, rec.t = ready, time()
          if len then rec.len, rec.source = len, "game" end
        end
        rec.len = rec.len or a.len
        rec.source = rec.source or "assumed"
        c.spellCooldowns[a.name] = rec
      elseif type(GetNumSpellTabs) == "function" then
        c.spellCooldowns[a.name] = nil -- the spellbook was read and doesn't have it
      end
    end
  end
end

-- One read at most every 2 seconds, however many events arrive.
local timerPending
local function ScheduleTimers()
  if timerPending or not ns.db or not (C_Timer and C_Timer.After) then return end
  timerPending = true
  C_Timer.After(2, function()
    timerPending = nil
    pcall(ns.UpdateTimers)
    if ns.RefreshCooldownView then ns.RefreshCooldownView() end
  end)
end

ns.On("BAG_UPDATE_COOLDOWN", ScheduleTimers)
ns.On("SPELL_UPDATE_COOLDOWN", ScheduleTimers)

-- Using the shaker or casting the spell starts its timer right away, then the
-- game's own number replaces the guess a second later.
ns.On("UNIT_SPELLCAST_SUCCEEDED", function(unit, _, spellID)
  if unit ~= "player" or not ns.db or not spellID then return end
  local c = ns.GetCharacter()
  if not c then return end
  local hit = false
  for _, a in ipairs(CATALOG) do
    if a.kind == "item" and ItemSpellID(a.itemID) == spellID then
      c.itemCooldowns = c.itemCooldowns or {}
      local rec = c.itemCooldowns[a.itemID] or { source = "assumed" }
      rec.len = rec.len or a.len
      rec.ready, rec.t = time() + rec.len, time()
      c.itemCooldowns[a.itemID] = rec
      hit = true
    elseif a.kind == "spell" and ns.db.knownSpells and ns.db.knownSpells[a.name] == spellID then
      c.spellCooldowns = c.spellCooldowns or {}
      local rec = c.spellCooldowns[a.name] or { source = "assumed", spellID = spellID }
      rec.len = rec.len or a.len
      rec.ready, rec.t = time() + rec.len, time()
      c.spellCooldowns[a.name] = rec
      hit = true
    end
  end
  if hit and C_Timer and C_Timer.After then
    C_Timer.After(1, function()
      pcall(ns.UpdateTimers)
      if ns.RefreshWindow then ns.RefreshWindow() end
    end)
  end
end)

-- One list for the tab, alerts and chat -------------------------------------

local function ItemName(itemID)
  if not itemID then return nil end
  if C_Item and type(C_Item.GetItemNameByID) == "function" then
    local ok, name = pcall(C_Item.GetItemNameByID, itemID)
    if ok and name then return name end
  end
  if type(GetItemInfo) == "function" then
    local ok, name = pcall(GetItemInfo, itemID)
    if ok and name then return name end
  end
  return nil
end

local function RecipeProfit(r)
  if not ns.PriceRecipe then return nil end
  local ok, priced = pcall(ns.PriceRecipe, r)
  return ok and type(priced) == "table" and priced.profit or nil
end

local function ReagentNames(r)
  local names = {}
  for _, rg in ipairs(r and r.reagents or {}) do
    names[#names + 1] = ItemName(rg.itemID) or ("item " .. rg.itemID)
  end
  return names
end

local function Finish(row, now)
  if row.ready then
    row.left = math.max(0, row.ready - now)
    if row.ready > 0 and row.len then
      row.lastUsed = row.ready - row.len
      if row.lastUsed > now then row.lastUsed = nil end
    end
  end
  row.short = ns.IsShortCooldown(row.len)
end

-- True when every profession with recipes is at 300.
local function AllMaxed(c)
  local any = false
  for _, p in pairs(c.professions or {}) do
    if p.recipes and next(p.recipes) then
      any = true
      if (p.skillLevel or 0) < 300 then return false end
    end
  end
  return any
end

local function ByProfit(a, b)
  if (a.profit ~= nil) ~= (b.profit ~= nil) then return a.profit ~= nil end
  if a.profit and b.profit and a.profit ~= b.profit then return a.profit > b.profit end
  return (a.name or "") < (b.name or "")
end

-- Every cooldown on every saved character. A row's `ready` is nil when the
-- addon can't know yet (the profession hasn't been opened since updating),
-- 0 or a past time when it's ready, and a future time while it waits.
function ns.BuildCooldownList(includeShort)
  local rows = {}
  if not ns.db then return rows end
  local now = time()
  local S = ns.db.settings
  if includeShort == nil then includeShort = (S.cdShowShort or 0) ~= 0 end

  for guid, c in pairs(ns.db.characters) do
    local name = c.name or "?"
    -- Recipes, one row per shared group or per recipe.
    local groups = {}
    for profName, p in pairs(c.professions or {}) do
      for recipeID, r in pairs(p.recipes or {}) do
        if r.learned and r.cdLen then
          local group = ns.CooldownGroup(r)
          local use = { name = r.name, itemID = r.output, profit = RecipeProfit(r), recipe = r, recipeID = recipeID }
          if group then
            groups[group] = groups[group] or { members = {}, profession = profName }
            table.insert(groups[group].members, use)
          else
            local known = r.cdReady or r.cdCheckedAt
            local row = {
              key = guid .. ":" .. recipeID, char = name, guid = guid, charTable = c,
              label = r.name or "?", kind = "recipe", profession = profName,
              ready = known and (r.cdReady or 0) or nil,
              len = r.cdLen, source = r.cdSource,
              bestUse = use, otherUses = {}, needs = ReagentNames(r),
            }
            Finish(row, now)
            rows[#rows + 1] = row
          end
        end
      end
    end
    for group, g in pairs(groups) do
      table.sort(g.members, ByProfit)
      local best = g.members[1]
      local ready, known = 0, false
      for _, m in ipairs(g.members) do
        if m.recipe.cdReady or m.recipe.cdCheckedAt then known = true end
        if m.recipe.cdReady and m.recipe.cdReady > ready then ready = m.recipe.cdReady end
      end
      local others = {}
      for i = 2, #g.members do others[#others + 1] = g.members[i] end
      local row = {
        key = guid .. ":group:" .. group, char = name, guid = guid, charTable = c,
        label = (GROUP_LABEL[group] or group) .. " (shared)", shortLabel = GROUP_LABEL[group] or group,
        kind = "recipe", group = group, profession = g.profession,
        ready = known and ready or nil,
        len = best.recipe.cdLen, source = best.recipe.cdSource,
        bestUse = best, otherUses = others, members = g.members, needs = ReagentNames(best.recipe),
      }
      Finish(row, now)
      rows[#rows + 1] = row
    end

    -- Items and spells from the catalog.
    for _, a in ipairs(CATALOG) do
      if a.kind == "item" then
        local owned = c.inventory and c.inventory[a.itemID]
        local skill = a.needs and SkillLevel(c, a.needs.skill)
        local eligible = owned and owned > 0 and (not a.needs or (skill and skill >= a.needs.rank))
        if eligible then
          local rec = c.itemCooldowns and c.itemCooldowns[a.itemID]
          local profit
          local out, inp = ns.WorkingPrice(a.output), ns.WorkingPrice(a.input)
          if out and inp then profit = out * ns.AH_CUT - inp end
          local row = {
            key = guid .. ":item:" .. a.itemID, char = name, guid = guid, charTable = c,
            label = ItemName(a.itemID) or a.name, kind = "item", itemID = a.itemID,
            ready = rec and rec.ready or nil,
            len = rec and rec.len or a.len, source = rec and rec.source or "assumed",
            bestUse = { name = ItemName(a.output) or "Refined Deeprock Salt", itemID = a.output, profit = profit },
            otherUses = {}, needs = { ItemName(a.input) or "Deeprock Salt" },
          }
          Finish(row, now)
          rows[#rows + 1] = row
        end
      elseif a.kind == "spell" and (not a.setting or (S[a.setting] or 0) ~= 0) then
        local rec = c.spellCooldowns and c.spellCooldowns[a.name]
        if rec then
          local row = {
            key = guid .. ":spell:" .. a.name, char = name, guid = guid, charTable = c,
            label = a.name, kind = "spell",
            ready = rec.ready, len = rec.len or a.len, source = rec.source or "assumed",
            bestUse = { name = AllMaxed(c) and "2 to 4 essences" or "Lowest skill +1" },
            otherUses = {}, needs = {},
          }
          Finish(row, now)
          rows[#rows + 1] = row
        end
      end
    end
  end

  local out = {}
  ns.cooldownShortHidden = 0
  for _, row in ipairs(rows) do
    if row.short and not includeShort then
      ns.cooldownShortHidden = ns.cooldownShortHidden + 1
    else
      out[#out + 1] = row
    end
  end

  local function State(row)
    if row.ready == nil then return 3 end
    return row.left == 0 and 1 or 2
  end
  table.sort(out, function(a, b)
    local sa, sb = State(a), State(b)
    if sa ~= sb then return sa < sb end
    if sa == 1 then
      local pa, pb = a.bestUse and a.bestUse.profit, b.bestUse and b.bestUse.profit
      if (pa ~= nil) ~= (pb ~= nil) then return pa ~= nil end
      if pa and pb and pa ~= pb then return pa > pb end
    elseif sa == 2 and a.left ~= b.left then
      return a.left < b.left
    end
    if a.char ~= b.char then return a.char < b.char end
    return a.label < b.label
  end)
  return out
end

-- Chat ------------------------------------------------------------------------

function ns.CooldownShortName(row) return row.shortLabel or row.label end
local ShortName = ns.CooldownShortName

-- The next waiting row (rows come sorted, so the first one is the soonest).
function ns.NextCooldown(rows)
  for _, row in ipairs(rows) do
    if row.ready and row.left > 0 then return row end
  end
  return nil
end

-- "3 cooldowns ready: Testalch Transmute, Testtailor Mooncloth. Next: Testalt Transmute in 1d 4h."
-- quiet: nil when nothing is ready and nothing comes ready within 12 hours.
function ns.CooldownSummary(rows, quiet)
  rows = rows or ns.BuildCooldownList()
  local ready = {}
  for _, row in ipairs(rows) do
    if row.ready and row.left == 0 then ready[#ready + 1] = row.char .. " " .. ShortName(row) end
  end
  local nxt = ns.NextCooldown(rows)
  if quiet and #ready == 0 and not (nxt and nxt.left <= SHORT) then return nil end
  local text
  if #ready == 0 then
    text = "no cooldowns ready."
  else
    text = string.format("%d %s ready: %s.", #ready, #ready == 1 and "cooldown" or "cooldowns", table.concat(ready, ", "))
  end
  if nxt then text = text .. string.format(" Next: %s %s in %s.", nxt.char, ShortName(nxt), ns.FormatCooldown(nxt.left)) end
  return text
end

-- /gs cd list: one character per line.
function ns.PrintCooldowns()
  local rows = ns.BuildCooldownList()
  if #rows == 0 then
    ns.Print("no cooldowns found yet. Open each profession once on each character.")
    return
  end
  local byChar, order = {}, {}
  for _, row in ipairs(rows) do
    if not byChar[row.char] then byChar[row.char] = {}; order[#order + 1] = row.char end
    local state
    if row.ready == nil then state = "open profession"
    elseif row.left == 0 then state = "|cff40ff40ready|r"
    else state = "in " .. ns.FormatCooldown(row.left) end
    table.insert(byChar[row.char], ShortName(row) .. " " .. state)
  end
  table.sort(order)
  ns.Print(ns.CooldownSummary(rows))
  for _, name in ipairs(order) do
    print("    " .. name .. ": " .. table.concat(byChar[name], ", "))
  end
  if (ns.cooldownShortHidden or 0) > 0 then
    print(string.format("    %d short ones hidden. Turn on \"Show short cooldowns\" in Settings to see them.", ns.cooldownShortHidden))
  end
end

-- Alerts ----------------------------------------------------------------------

local waiting = {}  -- [row key] = true while a row was seen waiting this session

-- Prints once when a row goes from waiting to ready while you play.
function ns.CheckCooldownAlerts()
  if not ns.db then return end
  ns.db.cdAlerted = ns.db.cdAlerted or {}
  local alerted = ns.db.cdAlerted
  local on = (ns.db.settings.cdReadyAlert or 0) ~= 0
  for _, row in ipairs(ns.BuildCooldownList(false)) do
    if row.ready then
      if row.left > 0 then
        waiting[row.key] = true
        -- Used again since the last alert, so it may alert again.
        if alerted[row.key] and alerted[row.key] < row.ready then alerted[row.key] = nil end
      else
        if waiting[row.key] and on and not row.short and alerted[row.key] ~= row.ready then
          alerted[row.key] = row.ready
          ns.Print(string.format("%s's %s is ready.", row.char, ShortName(row)))
          if SOUNDKIT and SOUNDKIT.TELL_MESSAGE and type(PlaySound) == "function" then
            pcall(PlaySound, SOUNDKIT.TELL_MESSAGE)
          end
        end
        waiting[row.key] = nil
      end
    end
  end
end

ns.On("PLAYER_LOGIN", function()
  if not (C_Timer and C_Timer.After) then return end
  C_Timer.After(5, function()
    pcall(ns.UpdateTimers)
    pcall(ns.CheckCooldownAlerts) -- notes what's waiting; nothing is ready "since" yet
  end)
  C_Timer.After(12, function()
    if ns.db and (ns.db.settings.cdLoginList or 0) ~= 0 then
      local ok, text = pcall(ns.CooldownSummary, nil, true)
      if ok and text then ns.Print(text) end
    end
  end)
  if type(C_Timer.NewTicker) == "function" then
    C_Timer.NewTicker(60, function() pcall(ns.CheckCooldownAlerts) end)
  end
end)
