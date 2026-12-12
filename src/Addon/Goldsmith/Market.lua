-- Goldsmith: optional market data from the Goldsmith Helper.
-- The helper is a small Windows program that reads the auction house from
-- Blizzard's own auction data every 30 minutes and writes it into a second
-- addon folder, Goldsmith_Market. Everything in this file checks for that
-- data first. Without it, or with the "Use helper data" setting at 0,
-- Goldsmith works exactly as it did before.
local addonName, ns = ...

local FIELDS = { "min", "med", "qty", "auctions", "m3", "m7", "m14", "m30", "soldPerDay", "days", "avgQty" }
local PRICE_FIELDS = { "min", "med", "m3", "m7", "m14", "m30" }
local FRESH_SECONDS = 6 * 3600

local source, itemCache, variantCache = nil, {}, {}

-- The helper's data table, or nil when it isn't installed or is turned off.
function ns.MarketData()
  local M = GoldsmithMarket
  if type(M) ~= "table" or type(M.items) ~= "table" then return nil end
  if ns.db and ns.db.settings and (ns.db.settings.useMarket or 1) == 0 then return nil end
  if M ~= source then source, itemCache, variantCache = M, {}, {} end
  return M
end

-- True when the helper's data exists at all, even if switched off.
function ns.MarketInstalled()
  return type(GoldsmithMarket) == "table" and type(GoldsmithMarket.items) == "table"
end

-- One number from the helper's data, or nil. The helper only writes plain numbers, but a
-- damaged or tampered file must never give the window a negative, infinite or NaN price.
local function Num(v)
  local n = tonumber(v)
  if n and (n ~= n or n < 0 or n >= 1e12) then return nil end
  return n
end

local function Parse(s)
  if type(s) ~= "string" then return nil end
  local r, i = {}, 1
  for v in (s .. ","):gmatch("([^,]*),") do
    if FIELDS[i] then r[FIELDS[i]] = Num(v) end
    i = i + 1
  end
  for _, k in ipairs(PRICE_FIELDS) do
    if r[k] == 0 then r[k] = nil end
  end
  r.qty, r.auctions, r.days, r.avgQty = r.qty or 0, r.auctions or 0, r.days or 0, r.avgQty or 0
  -- The usual price: two weeks if there is that much, else the shorter windows.
  r.usual = r.m14 or r.m7 or r.m30 or r.m3
  return r
end

-- Market row for an item: min, med, qty, auctions (now), m3/m7/m14/m30
-- (medians of daily medians), soldPerDay (estimate, may be nil), days,
-- avgQty, usual. Nil when the helper has no data for the item.
function ns.Market(itemID)
  local M = ns.MarketData()
  if not M or not itemID then return nil end
  local r = itemCache[itemID]
  if r == nil then
    r = Parse(M.items[itemID]) or false
    itemCache[itemID] = r
  end
  return r or nil
end

-- Same for one suffix or version of an item, keyed "itemID:bonus.bonus".
function ns.MarketVariant(key)
  local M = ns.MarketData()
  if not M or type(M.variants) ~= "table" then return nil end
  local r = variantCache[key]
  if r == nil then
    r = Parse(M.variants[key]) or false
    variantCache[key] = r
  end
  return r or nil
end

-- Seconds since the auction house snapshot the data came from.
function ns.MarketAge()
  local M = ns.MarketData()
  if not M or not M.t then return nil end
  return math.max(0, time() - M.t)
end

function ns.MarketFresh()
  local age = ns.MarketAge()
  return age ~= nil and age < FRESH_SECONDS
end

-- Lowest price listed in the latest snapshot, only while the data is fresh.
function ns.MarketNow(itemID)
  if not ns.MarketFresh() then return nil end
  local r = ns.Market(itemID)
  return r and r.qty > 0 and r.min or nil
end

-- "hot", "slow" or nil, plus the market row. Sold per day is an estimate:
-- the helper counts listings that vanish early, and a cancelled listing
-- looks the same as a sale.
function ns.MarketDemand(itemID)
  local r = ns.Market(itemID)
  if not r or not r.soldPerDay or r.days < 2 then return nil, r end
  local turnover = r.avgQty > 0 and r.soldPerDay / r.avgQty or nil
  if r.soldPerDay >= 2 and (not turnover or turnover >= 0.5) then return "hot", r end
  if r.soldPerDay < 0.5 and r.avgQty >= 3 then return "slow", r end
  return nil, r
end

-- Daily medians from the helper for an item, oldest first, 14 values with
-- the last one today. Only items Goldsmith asked the helper to watch.
function ns.MarketHistory(itemID)
  local M = ns.MarketData()
  local s = M and type(M.hist) == "table" and M.hist[itemID]
  if type(s) ~= "string" then return nil end
  local out = {}
  for v in (s .. ","):gmatch("([^,]*),") do
    local n = Num(v)
    out[#out + 1] = (n and n > 0) and n or false
  end
  return out
end

-- One line for /gs check on how suffix names are loading.
function ns.SuffixStatusText()
  if not ns.MarketData() then return "no helper data" end
  ns.BuildSuffixes()
  local d = ns.suffixDiag
  if not d or d.total == 0 then return "no suffix versions in the helper data" end
  local s = string.format("%d of %d named, %d with a suffix", d.named, d.total, d.withSuffix)
  if d.plainKey then
    s = s .. string.format(". Example without one: %s gave \"%s\"", d.plainKey, d.plainName)
  end
  if ns.db and ns.db.suffixForm then s = s .. ". Link type: " .. ns.db.suffixForm end
  if d.withSuffix == 0 then
    local first
    for key in pairs(GoldsmithMarket.variants or {}) do first = key; break end
    if first then s = s .. "\n  Suffix test: " .. ns.SuffixProbe(first) end
  end
  return s
end

function ns.MarketStatusText()
  if not ns.MarketInstalled() then return "not installed (optional)" end
  if not ns.MarketData() then return "installed, turned off in settings" end
  local M = GoldsmithMarket
  local items, variants = 0, 0
  for _ in pairs(M.items) do items = items + 1 end
  for _ in pairs(M.variants or {}) do variants = variants + 1 end
  local age = ns.MarketAge()
  local when = age and (ns.TimeAgo and ns.TimeAgo(M.t) or (math.floor(age / 60) .. " min ago")) or "?"
  local stale = (age and age >= FRESH_SECONDS) and " |cffff8040(old, is the helper running?)|r" or ""
  local house = tostring(M.house or "?"):sub(1, 64):gsub("|", "||")
  return string.format("%s, snapshot %s%s, %d items, %d suffix versions", house, when, stale, items, variants)
end

-- Suffix names ------------------------------------------------------------
-- A suffixed item ("of the Sorcerer") is the base item plus bonus IDs. The
-- game names it for us when we hand it a link carrying those bonus IDs.

-- Item info: newer clients answer C_Item.GetItemInfo, older ones the global.
local function Pass(ok, first, ...)
  if ok and first ~= nil then return first, ... end
  return nil
end

local function ItemInfo(x)
  if C_Item and type(C_Item.GetItemInfo) == "function" then
    local name = Pass(pcall(C_Item.GetItemInfo, x))
    if name then return Pass(pcall(C_Item.GetItemInfo, x)) end
  end
  if type(GetItemInfo) == "function" then return Pass(pcall(GetItemInfo, x)) end
  return nil
end
ns.ItemInfo = ItemInfo

local names = {}      -- key -> full name, or false while still loading
local plainTries = {} -- key -> times the game gave a name with no suffix
local PLAIN_TRIES = 3

-- The auction data gives each suffix as one number. Which link field the game
-- reads it from isn't documented for this ruleset, so every way is tried and
-- the one that gives a suffixed name is remembered.
local FORMS = { "bonus", "suffix", "negsuffix" }

local function LinkFor(key, form)
  local id, bonus = key:match("^(%d+):([%d%.]+)$")
  if not id then return nil end
  local list = {}
  for b in bonus:gmatch("%d+") do list[#list + 1] = b end
  if form == "suffix" then return "item:" .. id .. ":0:0:0:0:0:" .. list[1], tonumber(id) end
  if form == "negsuffix" then return "item:" .. id .. ":0:0:0:0:0:-" .. list[1], tonumber(id) end
  return "item:" .. id .. string.rep(":", 12) .. #list .. ":" .. table.concat(list, ":"), tonumber(id)
end

local scanTip
local function NameFromTooltip(link)
  if C_TooltipInfo and C_TooltipInfo.GetHyperlink then
    local ok, data = pcall(C_TooltipInfo.GetHyperlink, link)
    local line = ok and data and data.lines and data.lines[1]
    if line and line.leftText and line.leftText ~= "" then return line.leftText end
  end
  if not CreateFrame then return nil end
  if not scanTip then
    local ok, tip = pcall(CreateFrame, "GameTooltip", "GoldsmithScanTip", nil, "GameTooltipTemplate")
    if not ok or not tip then return nil end
    scanTip = tip
  end
  local ok = pcall(function()
    scanTip:SetOwner(WorldFrame, "ANCHOR_NONE")
    scanTip:ClearLines()
    scanTip:SetHyperlink(link)
  end)
  local fs = _G.GoldsmithScanTipTextLeft1
  local text = ok and fs and fs.GetText and fs:GetText() or nil
  pcall(scanTip.Hide, scanTip)
  if type(text) == "string" and text ~= "" and text ~= RETRIEVING_ITEM_INFO then return text end
  return nil
end

local function BaseName(itemID)
  if not itemID then return nil end
  if C_Item and type(C_Item.GetItemNameByID) == "function" then
    local ok, name = pcall(C_Item.GetItemNameByID, itemID)
    if ok and type(name) == "string" and name ~= "" then return name end
  end
  local name = ItemInfo(itemID)
  if name then return name end
  if C_Item and C_Item.RequestLoadItemDataByID then pcall(C_Item.RequestLoadItemDataByID, itemID) end
  return nil
end
ns.BaseItemName = BaseName

-- True when the full name carries more than the plain item's name.
local function HasSuffix(name, itemID)
  if not name then return false end
  local base = BaseName(itemID)
  if base and #name > #base and name:sub(1, #base) == base then return true end
  return name:find(" of ", 1, true) ~= nil and not (base and base:find(" of ", 1, true))
end

-- What the game calls a link, from the item info or the tooltip.
local function NameOf(link, itemID)
  local name
  local n, fullLink = ItemInfo(link)
  if n then
    name = n
    local fromLink = type(fullLink) == "string" and fullLink:match("%[(.-)%]")
    if fromLink and #fromLink > #name then name = fromLink end
  end
  if not HasSuffix(name, itemID) then
    local tip = NameFromTooltip(link)
    if tip and (not name or #tip > #name) then name = tip end
  end
  return name
end

-- Full name of a variant, or nil while the game is still loading it.
local function VariantName(key)
  local n = names[key]
  if n then return n end
  local saved = ns.db and ns.db.suffixForm
  local order = saved and { saved } or FORMS
  local plain
  for _, form in ipairs(order) do
    local link, itemID = LinkFor(key, form)
    if not link then return nil end
    local name = NameOf(link, itemID)
    if name and HasSuffix(name, itemID) then
      if ns.db and not saved then ns.db.suffixForm = form end
      names[key] = name
      return name
    end
    plain = plain or name
  end
  if not plain then return nil end
  -- The game can name the plain item before the suffix data arrives, so a
  -- name without a suffix is only kept after a few tries.
  plainTries[key] = (plainTries[key] or 0) + 1
  if plainTries[key] < PLAIN_TRIES then return nil end
  names[key] = plain
  return plain
end

-- For /gs check: what each way of building the link gives for one version.
function ns.SuffixProbe(key)
  local parts = {}
  for _, form in ipairs(FORMS) do
    local link, itemID = LinkFor(key, form)
    local n = ItemInfo(link)
    local tip = NameFromTooltip(link)
    parts[#parts + 1] = string.format('%s: info "%s", tooltip "%s"', form, tostring(n), tostring(tip))
  end
  local id = tonumber(key:match("^(%d+)"))
  return key .. " (plain item: \"" .. tostring(BaseName(id)) .. "\"). " .. table.concat(parts, "; ")
end
ns.MarketVariantName = VariantName

-- The suffix part of a full name, like "of the Sorcerer", or nil.
function ns.SuffixOf(full, base)
  if not full then return nil end
  if base and full:sub(1, #base) == base and #full > #base then
    local rest = full:sub(#base + 1):match("^%s*(.-)%s*$")
    if rest:match("^of ") then return rest end
  end
  return full:match(" (of .+)$")
end

-- Deals ---------------------------------------------------------------------

local DEAL_MIN_LISTINGS = 4

-- Reagents your characters use, listed now well under their usual price.
function ns.BuildDeals()
  local list = {}
  if not ns.MarketData() then return list end
  local drop = ns.db.settings.dealDrop or ns.defaults.dealDrop
  local floor = ns.db.settings.minMovePrice or 0
  local minSave = ns.db.settings.minMoveAmount or 0
  local usedBy = {}
  for _, c in pairs(ns.db.characters) do
    for _, p in pairs(c.professions or {}) do
      for _, r in pairs(p.recipes or {}) do
        if r.learned then
          for _, rg in ipairs(r.reagents or {}) do
            usedBy[rg.itemID] = usedBy[rg.itemID] or {}
            usedBy[rg.itemID][r.name or "?"] = true
          end
        end
      end
    end
  end
  for itemID, recipes in pairs(usedBy) do
    local m = ns.Market(itemID)
    -- The usual price needs 3 days of history. Until then, compare with the
    -- middle price of today's listings, when there are enough of them.
    local usual, early
    if m and m.days >= 3 and m.usual then
      usual = m.usual
    elseif m and m.med and m.auctions >= DEAL_MIN_LISTINGS then
      usual, early = m.med, true
    end
    -- Cheap reagents and tiny savings stay out when Settings asks for that.
    local small = usual and m.min and (usual < floor or usual - m.min < minSave)
    if usual and m.min and m.qty > 0 and m.min <= usual * (1 - drop) and not small then
      local crafts = {}
      for name in pairs(recipes) do crafts[#crafts + 1] = name end
      table.sort(crafts)
      list[#list + 1] = {
        name = BaseName(itemID) or ("item " .. itemID), output = itemID, itemID = itemID,
        now = m.min, usual = usual, under = 1 - m.min / usual, qty = m.qty, early = early,
        crafts = crafts, market = m, flags = early and { "today only" } or {},
      }
    end
  end
  table.sort(list, function(a, b)
    if a.under ~= b.under then return a.under > b.under end
    return a.name < b.name
  end)
  return list
end

-- Suffixes ------------------------------------------------------------------

ns.SUFFIX_MIN_ITEMS = 10

-- Every item with the same suffix carries the same bonus number, so the
-- game is asked to name one item per bonus number, and the suffix it gives
-- is remembered between sessions. About a hundred lookups cover every
-- suffixed item on the auction house.
local LEARN_KEYS = 3      -- items tried per bonus number before calling it plain
local LEARN_PER_BUILD = 300
local LEARN_TRIES = 5     -- builds a bonus number may stay unnamed before it counts as plain this session

local suffixMemoryChecked = false
local learnTries = {}     -- [bonus] = builds that looked it up without getting a name

local function BonusOf(key) return key:match("^%d+:(.+)$") end

local function SuffixMemory()
  local locale = GetLocale and GetLocale() or "enUS"
  if type(ns.db.suffixByBonus) ~= "table" or ns.db.suffixLocale ~= locale then
    ns.db.suffixByBonus, ns.db.suffixLocale = {}, locale
  end
  -- Numbers that gave no suffix get one more look each session, in case
  -- the game hadn't loaded them last time.
  if not suffixMemoryChecked then
    suffixMemoryChecked = true
    for b, v in pairs(ns.db.suffixByBonus) do
      if v == false then ns.db.suffixByBonus[b] = nil end
    end
  end
  return ns.db.suffixByBonus
end

-- Name the bonus numbers not learned yet. Returns how many are still loading.
local function LearnSuffixes(M, known)
  local sample = {}
  for key in pairs(M.variants) do
    local b = BonusOf(key)
    if b and known[b] == nil then
      local list = sample[b]
      if not list then list = {}; sample[b] = list end
      if #list < LEARN_KEYS then list[#list + 1] = key end
    end
  end
  local loading, lookups = 0, 0
  for b, keys in pairs(sample) do
    local plain, looked = 0, false
    for _, key in ipairs(keys) do
      if known[b] ~= nil or lookups >= LEARN_PER_BUILD then break end
      lookups = lookups + 1
      looked = true
      local name = VariantName(key)
      if name then
        local itemID = tonumber(key:match("^(%d+)"))
        local suffix = ns.SuffixOf(name, BaseName(itemID))
        if suffix then known[b] = suffix else plain = plain + 1 end
      end
    end
    -- Plain names from several different items: this number adds no suffix.
    if known[b] == nil and plain >= math.min(LEARN_KEYS, #keys) then known[b] = false end
    -- Items the game never names (an ID it doesn't have) stop being asked for after a few
    -- tries, so the Suffixes tab doesn't keep refreshing and querying the server.
    if known[b] == nil and looked then
      learnTries[b] = (learnTries[b] or 0) + 1
      if learnTries[b] >= LEARN_TRIES then known[b] = false end
    end
    if known[b] == nil then loading = loading + 1 end
  end
  return loading
end

-- Name of one suffixed item for display, like "Mithril Spurs of the Eagle".
function ns.SuffixItemName(it, suffix)
  local base = BaseName(it.itemID)
  return (base or ("item " .. tostring(it.itemID))) .. " " .. suffix
end

-- Each suffix, how much more its items fetch than the plain item, and how
-- many sell per day across every item carrying it. Returns the list and
-- how many suffixes are still loading their names.
function ns.BuildSuffixes()
  local list = {}
  local M = ns.MarketData()
  if not M or type(M.variants) ~= "table" then return list, 0 end
  local known = SuffixMemory()
  local pending = LearnSuffixes(M, known)
  local watched = {}
  for _, s in ipairs(ns.db.watchSuffixes or {}) do watched[s:lower()] = true end
  local groups = {}
  local diag = { total = 0, named = 0, withSuffix = 0 }
  ns.suffixDiag = diag
  for key in pairs(M.variants) do
    diag.total = diag.total + 1
    local b = BonusOf(key)
    local suffix = b and known[b]
    if suffix ~= nil then diag.named = diag.named + 1 end
    if suffix == false and not diag.plainKey then
      diag.plainKey = key
      diag.plainName = names[key] or BaseName(tonumber(key:match("^(%d+)"))) or "?"
    end
    local v = suffix and ns.MarketVariant(key)
    if v then
      diag.withSuffix = diag.withSuffix + 1
      local itemID = tonumber(key:match("^(%d+)"))
      local g = groups[suffix]
      if not g then
        g = { suffix = suffix, items = {}, sold = 0, soldKnown = false, listed = 0, ratios = {} }
        groups[suffix] = g
      end
      local base = ns.Market(itemID)
      local price = v.usual or v.med
      local ratio = price and base and base.usual and base.usual > 0 and price / base.usual or nil
      if ratio then g.ratios[#g.ratios + 1] = ratio end
      if v.soldPerDay then g.sold = g.sold + v.soldPerDay; g.soldKnown = true end
      g.listed = g.listed + v.qty
      g.items[#g.items + 1] = { key = key, itemID = itemID, price = price,
        ratio = ratio, soldPerDay = v.soldPerDay, qty = v.qty }
    end
  end
  local few = 0
  for suffix, g in pairs(groups) do
    -- A suffix on only a handful of items gives a premium from too few prices to trust.
    if #g.items < ns.SUFFIX_MIN_ITEMS and not watched[suffix:lower()] then
      few = few + 1
      groups[suffix] = nil
    end
  end
  ns.suffixFew = few
  for suffix, g in pairs(groups) do
    local premium = #g.ratios > 0 and (ns.Median(g.ratios) - 1) or nil
    table.sort(g.items, function(a, b)
      local sa, sb = a.soldPerDay or -1, b.soldPerDay or -1
      if sa ~= sb then return sa > sb end
      return (a.price or 0) > (b.price or 0)
    end)
    -- Only the best sellers are ever shown by name.
    for i = 1, math.min(8, #g.items) do g.items[i].name = ns.SuffixItemName(g.items[i], suffix) end
    local top = g.items[1]
    list[#list + 1] = {
      name = suffix, suffix = suffix, count = #g.items, premium = premium,
      soldPerDay = g.soldKnown and g.sold or nil, listed = g.listed,
      watched = watched[suffix:lower()] or false, items = g.items,
      output = top and top.itemID, flags = {},
    }
  end
  table.sort(list, function(a, b)
    if a.watched ~= b.watched then return a.watched end
    local pa, pb = a.premium or -99, b.premium or -99
    if pa ~= pb then return pa > pb end
    return a.name < b.name
  end)
  return list, pending
end

-- A suffix's premium over the plain items, day by day, oldest first with the
-- last value today, all its bonus numbers together. Each day is
-- { premium = 0.42, listed = 130 } or false when the helper has no prices.
-- The helper adds a day each day it runs, so the trend fills in over time.
function ns.SuffixTrend(suffix, days)
  days = days or 7
  local out = {}
  for i = 1, days do out[i] = false end
  local M = ns.MarketData()
  local S = M and M.sfx
  if type(S) ~= "table" or not ns.db or type(ns.db.suffixByBonus) ~= "table" then return out end
  local sumR, sumW, sumQ = {}, {}, {}
  for b, row in pairs(S) do
    if ns.db.suffixByBonus[b] == suffix and type(row) == "string" then
      local vals = {}
      for v in (row .. ","):gmatch("([^,]*),") do vals[#vals + 1] = v end
      for i = 1, days do
        local r, q = (vals[#vals - days + i] or ""):match("^(%d+):(%d+)$")
        r, q = tonumber(r), tonumber(q)
        if r then
          local w = math.max(q, 1)
          sumR[i] = (sumR[i] or 0) + r / 1000 * w
          sumW[i] = (sumW[i] or 0) + w
          sumQ[i] = (sumQ[i] or 0) + q
        end
      end
    end
  end
  for i = 1, days do
    if sumW[i] then out[i] = { premium = sumR[i] / sumW[i] - 1, listed = sumQ[i] } end
  end
  return out
end

-- Watching a suffix highlights it and keeps it at the top of the list.
function ns.ToggleWatchSuffix(suffix)
  ns.db.watchSuffixes = ns.db.watchSuffixes or {}
  for i, s in ipairs(ns.db.watchSuffixes) do
    if s:lower() == suffix:lower() then
      table.remove(ns.db.watchSuffixes, i)
      return false
    end
  end
  table.insert(ns.db.watchSuffixes, suffix)
  return true
end

-- What the helper should watch ------------------------------------------------
-- On logout Goldsmith saves which items matter to you, so the helper can
-- keep their history, fetch older prices and alert you about them.
-- Reagents are watched for deals (B), crafted items for price jumps (S).

local function Clean(name)
  return (tostring(name or ""):gsub("[|:]", " "))
end

function ns.SaveHelperWatch()
  if not ns.db then return end
  local buy, sell = {}, {}
  for _, c in pairs(ns.db.characters) do
    for _, p in pairs(c.professions or {}) do
      for _, r in pairs(p.recipes or {}) do
        if r.learned and r.output then sell[r.output] = true end
        if r.learned then
          for _, rg in ipairs(r.reagents or {}) do buy[rg.itemID] = true end
        end
      end
    end
  end
  local parts = {}
  local function Add(kind, itemID)
    parts[#parts + 1] = kind .. ":" .. itemID .. ":" .. Clean(BaseName(itemID) or ("item " .. itemID))
  end
  for itemID in pairs(buy) do
    if not sell[itemID] then Add("B", itemID) end
  end
  for itemID in pairs(sell) do Add("S", itemID) end
  table.sort(parts)
  ns.db.helperWatch = table.concat(parts, "|")
  ns.db.helperFaction = UnitFactionGroup and UnitFactionGroup("player") or nil
end

ns.On("PLAYER_LOGOUT", function()
  pcall(ns.SaveHelperWatch)
end)

-- What changed since last time -------------------------------------------------

function ns.MarketChanges(limit)
  local M = ns.MarketData()
  if not M then return nil end
  local snap = ns.db.marketSnap
  local moves = {}
  local floor = ns.db.settings.minMovePrice or 0
  local minMove = ns.db.settings.minMoveAmount or 0
  if snap and snap.t ~= M.t then
    for itemID in pairs(ns.TrackedItems()) do
      local m = ns.Market(itemID)
      local before = snap.med and snap.med[itemID]
      if m and m.med and before and before > 0 then
        local change = m.med / before - 1
        -- The higher of the two prices decides, so a jump from 50s to 3g still shows.
        local small = math.max(m.med, before) < floor or math.abs(m.med - before) < minMove
        if math.abs(change) >= 0.2 and not small then
          moves[#moves + 1] = { itemID = itemID, change = change, now = m.med, before = before }
        end
      end
    end
  end
  table.sort(moves, function(a, b) return math.abs(a.change) > math.abs(b.change) end)
  while #moves > (limit or 5) do table.remove(moves) end
  return moves, snap
end

local function SaveSnapshot()
  local M = ns.MarketData()
  if not M then return end
  local med = {}
  for itemID in pairs(ns.TrackedItems()) do
    local m = ns.Market(itemID)
    if m and m.med then med[itemID] = m.med end
  end
  ns.db.marketSnap = { t = M.t, med = med }
end

-- Waits for the game to load item names before printing, since a fresh login
-- has an empty item cache. Gives up after about 6 seconds and prints what it has.
local NAME_WAIT_TRIES = 12

local function NamesReady(moves)
  local ready = true
  for _, mv in ipairs(moves) do
    if not BaseName(mv.itemID) then ready = false end
  end
  return ready
end

local function PrintMoves(moves, snap, deals)
  if snap and #moves > 0 then
    ns.Print("since " .. (ns.TimeAgo and ns.TimeAgo(snap.t) or "last time") .. ", these moved the most:")
    for _, mv in ipairs(moves) do
      local pct = math.floor(math.abs(mv.change) * 100 + 0.5)
      print(string.format("    %s %s %d%%, now %s (was %s)", BaseName(mv.itemID) or ("item " .. mv.itemID),
        mv.change > 0 and "|cff40ff40up|r" or "|cffff6060down|r", pct,
        ns.FormatMoney(mv.now), ns.FormatMoney(mv.before)))
    end
  end
  if #deals > 0 then
    ns.Print(#deals .. (#deals == 1 and " reagent is" or " reagents are")
      .. " listed well under the usual price right now. See the Deals tab.")
  end
end

function ns.PrintMarketChanges()
  local moves, snap = ns.MarketChanges(5)
  if not moves then return end
  local deals = ns.BuildDeals()
  SaveSnapshot()
  local tries = 0
  local function Try()
    tries = tries + 1
    if NamesReady(moves) or tries >= NAME_WAIT_TRIES or not (C_Timer and C_Timer.After) then
      PrintMoves(moves, snap, deals)
    else
      C_Timer.After(0.5, function() pcall(Try) end)
    end
  end
  Try()
end

ns.On("PLAYER_LOGIN", function()
  if not ns.MarketData() then return end
  C_Timer.After(10, function() pcall(ns.PrintMarketChanges) end)
end)

-- Auctionator shopping list with every reagent currently on the Deals tab.
function ns.ShopForDeals()
  local deals = ns.BuildDeals()
  if #deals == 0 then
    ns.Print("no deals right now")
    return
  end
  local items = {}
  for _, d in ipairs(deals) do items[#items + 1] = { itemID = d.itemID } end
  ns.MakeShoppingList(items, "deals")
end
