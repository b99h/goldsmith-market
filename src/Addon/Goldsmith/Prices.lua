-- Goldsmith: price record from Auctionator scans, and the median working price.
local addonName, ns = ...

local CALLER = "Goldsmith"
local DEDUPE_SECONDS = 600 -- the same price seen again within 10 min is the same scan

local function AuctionatorAPI()
  return Auctionator and Auctionator.API and Auctionator.API.v1
end

function ns.HasAuctionator()
  local A = AuctionatorAPI()
  return A ~= nil and type(A.GetAuctionPriceByItemID) == "function"
end

-- Latest price Auctionator holds for an item, in copper, or nil.
function ns.AuctionatorPrice(itemID)
  local A = AuctionatorAPI()
  if not A or type(A.GetAuctionPriceByItemID) ~= "function" then return nil end
  local ok, price = pcall(A.GetAuctionPriceByItemID, CALLER, itemID)
  if ok and type(price) == "number" and price > 0 then return price end
  return nil
end

-- Days since Auctionator last saw the item, or nil if unknown.
local function PriceAgeDays(itemID)
  local A = AuctionatorAPI()
  if not A or type(A.GetAuctionAgeByItemID) ~= "function" then return nil end
  local ok, age = pcall(A.GetAuctionAgeByItemID, CALLER, itemID)
  if ok and type(age) == "number" then return age end
  return nil
end

-- Today's price: Auctionator's when it scanned today, else the helper's
-- latest snapshot when the optional helper is installed, else Auctionator's
-- older price.
function ns.CurrentPrice(itemID)
  local a = ns.AuctionatorPrice(itemID)
  local age = PriceAgeDays(itemID)
  if a and age == 0 then return a end
  local m = ns.MarketNow and ns.MarketNow(itemID)
  if m then return m end
  if a then return a end
  local r = ns.Market and ns.Market(itemID)
  return r and r.min or nil
end

-- Every reagent and output item in any saved character's learned recipes.
function ns.TrackedItems()
  local items = {}
  for _, c in pairs(ns.db.characters) do
    for _, p in pairs(c.professions or {}) do
      -- Unlearned recipes too, so "Recipes to buy" has a price history.
      for _, r in pairs(p.recipes or {}) do
        if r.output then items[r.output] = true end
        for _, rg in ipairs(r.reagents or {}) do items[rg.itemID] = true end
      end
    end
  end
  return items
end

local function Prune(list, now)
  local cutoff = now - ns.db.settings.historyDays * 86400
  local kept = {}
  for _, e in ipairs(list) do
    if e.t >= cutoff then kept[#kept + 1] = e end
  end
  local max = ns.db.settings.maxEntries
  while #kept > max do table.remove(kept, 1) end
  return kept
end

-- Saves Auctionator's current price for each tracked item. Returns how many were saved.
function ns.RecordPrices(reason)
  if not ns.db or not ns.HasAuctionator() then return 0 end
  local now = time()
  local count = 0
  for itemID in pairs(ns.TrackedItems()) do
    local price = ns.AuctionatorPrice(itemID)
    local age = PriceAgeDays(itemID)
    -- Skip prices Auctionator didn't refresh today; they'd count one old scan twice.
    if price and (age == nil or age == 0) then
      local list = ns.db.prices[itemID] or {}
      local last = list[#list]
      local duplicate = last and last.p == price and (now - last.t) < DEDUPE_SECONDS
      if not duplicate then
        list[#list + 1] = { t = now, p = price }
        count = count + 1
      end
      ns.db.prices[itemID] = Prune(list, now)
    end
  end
  ns.db.lastRecorded = now
  if ns.RefreshWindow then ns.RefreshWindow() end
  return count
end

local function Median(values)
  local n = #values
  if n == 0 then return nil end
  table.sort(values)
  if n % 2 == 1 then return values[(n + 1) / 2] end
  return (values[n / 2] + values[n / 2 + 1]) / 2
end
ns.Median = Median

-- Working price: median of recorded scans within the history window.
-- Falls back to Auctionator's latest price when nothing is recorded yet.
-- Returns price (copper or nil) and how many scans it is based on.
function ns.WorkingPrice(itemID)
  local list = ns.db.prices[itemID]
  local values = {}
  if list then
    local cutoff = time() - ns.db.settings.historyDays * 86400
    for _, e in ipairs(list) do
      if e.t >= cutoff then values[#values + 1] = e.p end
    end
  end
  local m = ns.Market and ns.Market(itemID)
  -- Too few of your own scans: the helper's two week price, if installed.
  if #values < ns.db.settings.minScans and m and m.usual and m.days > #values then
    return m.usual, m.days
  end
  if #values > 0 then return Median(values), #values end
  return ns.CurrentPrice(itemID), 0
end

-- Median, scan count and time of the newest recorded scan for an item.
function ns.PriceInfo(itemID)
  local list = ns.db.prices[itemID]
  local values, newest = {}, nil
  if list then
    local cutoff = time() - ns.db.settings.historyDays * 86400
    for _, e in ipairs(list) do
      if e.t >= cutoff then
        values[#values + 1] = e.p
        if not newest or e.t > newest then newest = e.t end
      end
    end
  end
  local m = ns.Market and ns.Market(itemID)
  if #values < ns.db.settings.minScans and m and m.usual and m.days > #values then
    return m.usual, m.days, GoldsmithMarket.t
  end
  return Median(values), #values, newest
end

-- Daily medians for the chart and sparklines. Returns `days` slots, oldest
-- first; slot `days` is the last 24 hours. A slot is { median, n, t } with
-- median nil when nothing was recorded that day.
function ns.DailySeries(itemID, days)
  days = days or 7
  local now = time()
  local buckets = {}
  for i = 1, days do buckets[i] = {} end
  for _, e in ipairs(ns.db.prices[itemID] or {}) do
    local d = math.floor((now - e.t) / 86400)
    if d >= 0 and d < days then
      local b = buckets[days - d]
      b[#b + 1] = e.p
    end
  end
  local series = {}
  for i = 1, days do
    local n = #buckets[i]
    series[i] = { median = Median(buckets[i]), n = n, t = now - (days - i) * 86400 }
  end
  -- Days with no scan of your own borrow the helper's daily price, if installed.
  local hist = ns.MarketHistory and ns.MarketHistory(itemID)
  if hist then
    for i = 1, days do
      local h = hist[#hist - (days - i)]
      if not series[i].median and h then series[i].median, series[i].market = h, true end
    end
  elseif ns.Market then
    local m = ns.Market(itemID)
    if m and m.med and not series[days].median and ns.MarketFresh() then
      series[days].median, series[days].market = m.med, true
    end
  end
  return series
end

-- Price points recorded in the last 7 days, across every item.
function ns.PricesThisWeek()
  local cutoff = time() - 7 * 86400
  local n = 0
  for _, list in pairs(ns.db.prices) do
    for _, e in ipairs(list) do
      if e.t >= cutoff then n = n + 1 end
    end
  end
  return n
end

-- Today's Auctionator price against the recorded median, as a fraction
-- (0.1 means 10% above). Nil when either is missing.
function ns.PriceChange(itemID)
  local median = ns.PriceInfo(itemID)
  local current = ns.CurrentPrice(itemID)
  if not median or not current or median <= 0 then return nil end
  return current / median - 1
end

-- One plain sentence on whether now is a good time to post, plus a color.
-- Based only on price: Auctionator doesn't record how many sold.
function ns.MarketNote(itemID)
  local S = ns.db.settings
  local median, n = ns.PriceInfo(itemID)
  local current = ns.CurrentPrice(itemID)
  if not median and not current then
    return "No price yet. Scan the auction house to start its history.", 0.6, 0.6, 0.6
  end
  if not median or n < S.minScans then
    return string.format("Only %d scan%s so far. Give it a few days before trusting this price.",
      n or 0, n == 1 and "" or "s"), 1, 0.75, 0.3
  end
  if not current then
    return "Not seen on the auction house in today's scan. Check before you post.", 1, 0.75, 0.3
  end
  local change = current / median - 1
  if current < median * (1 - S.floodedDrop) then
    return string.format("Flooded: today's price is %d%% under its usual level. Hold off posting.",
      math.floor(-change * 100 + 0.5)), 1, 0.4, 0.4
  end
  if change >= 0.1 then
    return string.format("Selling %d%% above its week median. A good time to post.",
      math.floor(change * 100 + 0.5)), 0.25, 1, 0.25
  end
  if change >= 0 then
    return "At or above its week median. A fine time to post.", 0.25, 1, 0.25
  end
  return "A little under its week median, still in the normal range. Posting is fine.", 1, 1, 1
end

function ns.SetupPriceHooks()
  local A = AuctionatorAPI()
  if A and type(A.RegisterForDBUpdate) == "function" then
    local ok = pcall(A.RegisterForDBUpdate, CALLER, function()
      -- Auctionator may fire this several times during a scan; wait for it to settle.
      if ns.recordTimer then ns.recordTimer:Cancel() end
      ns.recordTimer = C_Timer.NewTimer(5, function()
        ns.recordTimer = nil
        ns.RecordPrices("scan")
      end)
    end)
    if ok then ns.usingScanCallback = true end
  end
end

-- Fallback: record whenever the auction house closes.
ns.On("AUCTION_HOUSE_CLOSED", function()
  if not ns.usingScanCallback then ns.RecordPrices("ah closed") end
end)
