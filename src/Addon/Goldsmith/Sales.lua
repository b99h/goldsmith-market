-- Goldsmith: sales tracking from auction house mail.
-- Whenever you open a mailbox, this reads the AH mails sitting in it:
-- "Auction successful" (what sold, how many, for how much), "Auction
-- expired" and "Auction cancelled". It only reads. Nothing is opened,
-- taken or deleted, and each mail is counted once however often you look.
local addonName, ns = ...

local KEEP_DAYS = 60    -- sale records older than this are dropped
local WINDOW_DAYS = 30  -- stats look back this far
local MAIL_DAYS = 30    -- AH mail lasts 30 days, used to work out when it arrived
local MATCH_SLACK = 2 * 3600
local MAX_NAME_LENGTH = 80     -- longer than any item name with its "(20)" count
local MAX_UNKNOWN_NAMES = 200  -- names kept while waiting for their item to be known
ns.SALES_MIN_DAYS = 3   -- days of tracking before sales set crafts per day
ns.SALES_MIN_OUTCOMES = 3

local function DB()
  local db = ns.db
  db.sales = db.sales or {}         -- [itemID] = { { k, t, q, g, n }, ... }
  db.salesByName = db.salesByName or {} -- [lower name] = same, until the item is known
  db.itemNames = db.itemNames or {} -- [lower name] = itemID
  db.mailSeen = db.mailSeen or {}   -- fingerprints of mail already counted
  return db
end

local function Lower(s) return type(s) == "string" and s:lower() or nil end

local function NameOf(itemID)
  if not itemID then return nil end
  if C_Item and type(C_Item.GetItemNameByID) == "function" then
    local ok, name = pcall(C_Item.GetItemNameByID, itemID)
    if ok and type(name) == "string" then return name end
  end
  if type(GetItemInfo) == "function" then
    local ok, name = pcall(GetItemInfo, itemID)
    if ok and type(name) == "string" then return name end
  end
  return nil
end

function ns.LearnItemName(itemID, name)
  name = name or NameOf(itemID)
  if itemID and name then DB().itemNames[name:lower()] = itemID end
end

-- Maps every crafted item we know to its name, so a sale mail (which only
-- names the item) can be tied to the craft.
local function LearnCraftNames()
  local db = DB()
  for _, c in pairs(db.characters or {}) do
    for _, p in pairs(c.professions or {}) do
      for _, r in pairs(p.recipes or {}) do
        if r.output then
          local name = NameOf(r.output)
          if name then
            db.itemNames[name:lower()] = r.output
          elseif C_Item and type(C_Item.RequestLoadItemDataByID) == "function" then
            pcall(C_Item.RequestLoadItemDataByID, r.output)
          end
        end
      end
    end
  end
end

local function Prune(list)
  local cutoff = time() - KEEP_DAYS * 86400
  local out = {}
  for _, rec in ipairs(list) do
    if rec.t >= cutoff then out[#out + 1] = rec end
  end
  while #out > 300 do table.remove(out, 1) end
  return out
end

-- Moves sales recorded by name over to their item once the name is known.
function ns.ResolveSaleNames()
  local db = DB()
  for name, list in pairs(db.salesByName) do
    local itemID = db.itemNames[name]
    if itemID then
      local into = db.sales[itemID] or {}
      for _, rec in ipairs(list) do into[#into + 1] = rec end
      table.sort(into, function(a, b) return a.t < b.t end)
      db.sales[itemID] = Prune(into)
      db.salesByName[name] = nil
    end
  end
end

local function AddRecord(itemID, name, rec)
  local db = DB()
  if not itemID and name then itemID = db.itemNames[name:lower()] end
  if itemID then
    local list = db.sales[itemID] or {}
    list[#list + 1] = rec
    db.sales[itemID] = Prune(list)
  elseif name then
    local key = name:lower()
    local list = db.salesByName[key]
    if not list then
      -- Keep the waiting names bounded: a new one pushes out the one heard from longest ago.
      local count, oldestKey, oldestT = 0, nil, nil
      for k, l in pairs(db.salesByName) do
        count = count + 1
        local t = (l[#l] and l[#l].t) or 0
        if not oldestT or t < oldestT then oldestKey, oldestT = k, t end
      end
      if count >= MAX_UNKNOWN_NAMES and oldestKey then db.salesByName[oldestKey] = nil end
      list = {}
    end
    list[#list + 1] = rec
    db.salesByName[key] = Prune(list)
  end
end

-- "Auction expired: %s" becomes a pattern that captures the item.
local function SubjectPattern(fmt, fallback)
  if type(fmt) ~= "string" or not fmt:find("%%s") then fmt = fallback end
  local p = fmt:gsub("[%(%)%.%+%-%*%?%[%]%^%$]", "%%%0")
  p = p:gsub("%%s", "(.+)", 1)
  return "^" .. p .. "$"
end

local patterns
local function Patterns()
  if not patterns then
    patterns = {
      sold = SubjectPattern(AUCTION_SOLD_MAIL_SUBJECT, "Auction successful: %s"),
      expired = SubjectPattern(AUCTION_EXPIRED_MAIL_SUBJECT, "Auction expired: %s"),
      cancelled = SubjectPattern(AUCTION_REMOVED_MAIL_SUBJECT, "Auction cancelled: %s"),
    }
  end
  return patterns
end

-- "Linen Cloth (20)" -> "Linen Cloth", 20
local function SplitCount(text)
  if not text then return nil, nil end
  -- Item names never hold | (the start of the game's colour and link codes) or control
  -- characters, so they're dropped before the name is stored or printed.
  text = text:gsub("[%c|]", ""):sub(1, MAX_NAME_LENGTH)
  local name, n = text:match("^(.-)%s*%((%d+)%)$")
  if name and name ~= "" then return name, tonumber(n) end
  return text, nil
end

-- Reads one mail. Returns a record with kind, name, itemID, qty, gross,
-- net and arrival time, or nil when it isn't an AH sale, expiry or cancel.
local function ReadMail(i)
  local ok, _, _, _, subject, money, cod, daysLeft, itemCount, _, _, _, canReply = pcall(GetInboxHeaderInfo, i)
  if not ok or type(subject) ~= "string" then return nil end
  -- Auction house mail can't be answered and never asks for C.O.D. Mail that can came from a
  -- player, so it's never counted, whatever its subject says.
  if canReply or (tonumber(cod) or 0) > 0 then return nil end
  -- Fingerprint from parts of the mail that never change while it sits there.
  local fp = subject .. "|" .. tostring(money or 0)
  local arrival = time() - math.floor((MAIL_DAYS - (daysLeft or MAIL_DAYS)) * 86400)
  local P = Patterns()

  if type(GetInboxInvoiceInfo) == "function" then
    local ok2, kind, itemName, _, bid, _, _, consignment, _, _, _, count = pcall(GetInboxInvoiceInfo, i)
    if ok2 and kind == "seller" and itemName and (money or 0) > 0 then
      local qty = tonumber(count) or select(2, SplitCount(subject:match(P.sold))) or 1
      if qty < 1 then qty = 1 end
      local gross = tonumber(bid) or ((money or 0) / ns.AH_CUT)
      local net = tonumber(bid) and (gross - (tonumber(consignment) or gross * (1 - ns.AH_CUT))) or (money or 0)
      return { k = "sold", name = itemName, q = qty, g = gross, n = net, t = arrival, fp = fp }
    end
    if ok2 and kind then return nil end -- buyer invoices and pending sales
  end

  local soldText = subject:match(P.sold)
  if soldText and (money or 0) > 0 then
    -- No invoice reader: fall back to the subject and the gold attached.
    local name, qty = SplitCount(soldText)
    return { k = "sold", name = name, q = qty or 1, g = (money or 0) / ns.AH_CUT, n = money or 0, t = arrival, fp = fp }
  end

  for _, kind in ipairs({ "expired", "cancelled" }) do
    local text = subject:match(P[kind])
    if text then
      local name, qty = SplitCount(text)
      local itemID, total = nil, 0
      if type(GetInboxItem) == "function" then
        for a = 1, math.max(1, itemCount or 1) do
          local ok3, iname, id, _, n = pcall(GetInboxItem, i, a)
          if ok3 and iname then
            if type(id) == "number" then itemID = itemID or id; ns.LearnItemName(id, iname) end
            total = total + (tonumber(n) or 0)
          end
        end
      end
      if total > 0 then qty = total end
      return { k = kind, name = name, itemID = itemID, q = qty or 1, t = arrival, fp = fp }
    end
  end
  return nil
end

local function Key(m)
  return m.k .. "|" .. m.fp
end

-- Reads the whole inbox and records any AH mail not counted before.
function ns.ScanMail()
  if type(GetInboxNumItems) ~= "function" or type(GetInboxHeaderInfo) ~= "function" then return 0 end
  local db = DB()
  local now = time()
  db.salesSince = db.salesSince or now
  db.lastMailScan = now
  LearnCraftNames()

  -- Forget fingerprints of mail that can no longer be in the inbox.
  local keep = {}
  for _, s in ipairs(db.mailSeen) do
    if s.a > now - (MAIL_DAYS + 2) * 86400 then keep[#keep + 1] = s end
  end
  db.mailSeen = keep

  local ok, n = pcall(GetInboxNumItems)
  if not ok or type(n) ~= "number" then return 0 end
  local used, added = {}, 0
  for i = 1, n do
    local m = ReadMail(i)
    if m then
      local key = Key(m)
      local match
      for idx, s in ipairs(db.mailSeen) do
        if not used[idx] and s.k == key and math.abs(s.a - m.t) <= MATCH_SLACK then
          match = idx
          break
        end
      end
      if match then
        used[match] = true
      else
        db.mailSeen[#db.mailSeen + 1] = { k = key, a = m.t }
        used[#db.mailSeen] = true
        AddRecord(m.itemID, m.name, { k = m.k, t = m.t, q = m.q, g = m.g, n = m.n, name = m.name })
        added = added + 1
      end
    end
  end
  ns.ResolveSaleNames()
  if added > 0 and ns.RefreshWindow then ns.RefreshWindow() end
  return added
end

-- Sales numbers for one item over the last 30 days.
-- sold, gross, net, auctions (sales mails), unsold (expired + cancelled units),
-- outcomes (auctions that ended either way), sellRate, avgNet (each),
-- perDay (only once tracking has run SALES_MIN_DAYS), span (days tracked).
function ns.SalesStats(itemID)
  local db = ns.db
  if not itemID or not db then return nil end
  if db.salesByName and next(db.salesByName) then
    ns.LearnItemName(itemID)
    ns.ResolveSaleNames()
  end
  local list = db.sales and db.sales[itemID]
  local now = time()
  local span = db.salesSince and math.min(WINDOW_DAYS, (now - db.salesSince) / 86400) or 0
  local st = { sold = 0, gross = 0, net = 0, auctions = 0, unsold = 0, outcomes = 0, span = span,
    tracking = db.salesSince ~= nil, recentSold = 0 }
  local cutoff = now - WINDOW_DAYS * 86400
  local recentCut = now - math.max(span, 1) * 86400
  for _, rec in ipairs(list or {}) do
    if rec.t >= cutoff then
      if rec.k == "sold" then
        st.sold = st.sold + rec.q
        st.gross = st.gross + (rec.g or 0)
        st.net = st.net + (rec.n or 0)
        st.auctions = st.auctions + 1
        if rec.t >= recentCut then st.recentSold = st.recentSold + rec.q end
      else
        st.unsold = st.unsold + rec.q
      end
      st.outcomes = st.outcomes + 1
    end
  end
  if st.sold + st.unsold > 0 then st.sellRate = st.sold / (st.sold + st.unsold) end
  if st.sold > 0 then st.avgNet = st.net / st.sold; st.avgGross = st.gross / st.sold end
  if span >= ns.SALES_MIN_DAYS then st.perDay = st.recentSold / span end
  return st
end

-- How many to plan per day for this item: from real sales once there's
-- enough history, otherwise the "crafts per day" setting.
function ns.UnitsPerDay(itemID)
  local S = ns.db.settings
  local st = ns.SalesStats(itemID)
  if (S.useSalesRate or 1) ~= 0 and st and st.perDay and st.outcomes >= ns.SALES_MIN_OUTCOMES then
    local u = math.floor(st.perDay + 0.5)
    if u < 1 then u = 1 end
    if u > 50 then u = 50 end
    return u, "sales", st
  end
  -- The optional helper's estimate of how many sell on the whole AH, times
  -- the share you expect to win.
  local m = ns.Market and ns.Market(itemID)
  if m and m.soldPerDay and m.days >= 2 then
    local u = math.floor(m.soldPerDay * (S.marketShare or 0.25) + 0.5)
    if u < 1 then u = 1 end
    if u > 50 then u = 50 end
    return u, "market", st
  end
  return S.dailyCap, "setting", st
end

-- One line for chat or a tooltip.
function ns.SalesSummary(st)
  if not st or not st.tracking then return "not tracked yet, open a mailbox to start" end
  if st.outcomes == 0 then return "none in the last 30 days" end
  local parts = { st.sold .. " sold" }
  if st.avgNet then parts[#parts + 1] = "avg " .. ns.FormatMoney(st.avgNet) .. " each after the AH cut" end
  if st.sellRate then parts[#parts + 1] = string.format("%d%% of listings sold", math.floor(st.sellRate * 100 + 0.5)) end
  return table.concat(parts, ", ")
end

-- /gs sales: totals and the latest sales in chat.
function ns.PrintSales()
  local db = DB()
  if not db.salesSince then
    ns.Print("no sales recorded yet. Open a mailbox once and Goldsmith starts reading your AH mail.")
    return
  end
  local recent, soldTotal, netTotal, items = {}, 0, 0, 0
  for itemID, list in pairs(db.sales) do
    items = items + 1
    for _, rec in ipairs(list) do
      if rec.k == "sold" then
        recent[#recent + 1] = { itemID = itemID, rec = rec }
        if rec.t >= time() - WINDOW_DAYS * 86400 then
          soldTotal = soldTotal + rec.q
          netTotal = netTotal + (rec.n or 0)
        end
      end
    end
  end
  for name, list in pairs(db.salesByName) do
    for _, rec in ipairs(list) do
      if rec.k == "sold" then recent[#recent + 1] = { name = rec.name or name, rec = rec } end
    end
  end
  table.sort(recent, function(a, b) return a.rec.t > b.rec.t end)
  ns.Print(string.format("tracking started %s. Last 30 days: %d sold for %s after the AH cut, across %d items.",
    ns.TimeAgo(db.salesSince), soldTotal, ns.FormatMoney(netTotal), items))
  for i = 1, math.min(8, #recent) do
    local r = recent[i]
    -- Names saved by older versions came straight from mail subjects, so | is escaped here too.
    local name = tostring(r.name or NameOf(r.itemID) or ("item " .. r.itemID)):gsub("|", "||")
    print(string.format("    %s x%d for %s, %s", name, r.rec.q, ns.FormatMoney(r.rec.n), ns.TimeAgo(r.rec.t)))
  end
end

-- Mail events. A short delay lets the inbox finish loading first.
local pending = false
local function Queue()
  if pending or not ns.db then return end
  pending = true
  local function run()
    pending = false
    local ok, err = pcall(ns.ScanMail)
    if not ok then ns.Print("couldn't read mail: " .. tostring(err)) end
  end
  if C_Timer and type(C_Timer.After) == "function" then C_Timer.After(0.5, run) else run() end
end
ns.On("MAIL_SHOW", Queue)
ns.On("MAIL_INBOX_UPDATE", Queue)
