-- Goldsmith: the /gs window, styled as an auctioneer's desk.
-- Three plaques up top (best craft, market momentum, last scan), a ranked
-- table on the left with 7 day sparklines, and a price history chart with a
-- market note for the selected craft on the right. Tabs along the bottom.
local addonName, ns = ...

local WIDTH, HEIGHT = 960, 620
local ROW_HEIGHT = 24
local DAYS = 7
local TABLE_W = 612          -- left panel
local CONTENT_W = TABLE_W - 30
local PANEL_X = TABLE_W + 24 -- right panel starts here
local PANEL_W = WIDTH - PANEL_X - 18
local TOP_PLAQUES = -34
local TOOLBAR_Y = -108
local TABLE_TOP = -136
local BOTTOM = 46

local GOLD = { 0.85, 0.68, 0.25 }

local VIEWS = {
  plan = {
    title = "Gold Plan: all characters",
    cols = {
      { key = "name",    title = "Craft",          width = 196, justify = "LEFT", icon = true },
      { key = "crafter", title = "Crafter",        width = 78,  justify = "LEFT" },
      { key = "profit",  title = "Profit / craft", width = 92,  justify = "RIGHT" },
      { key = "perHour", title = "Gold / hour",    width = 92,  justify = "RIGHT" },
      { key = "trend",   title = "7 days",         width = 64,  justify = "CENTER", spark = true },
      { key = "flags",   title = "Notes",          width = 60,  justify = "LEFT" },
    },
  },
  recipes = {
    title = "Recipes to buy",
    cols = {
      { key = "name",        title = "Recipe",      width = 190, justify = "LEFT", icon = true },
      { key = "char",        title = "For",         width = 74,  justify = "LEFT" },
      { key = "recipePrice", title = "Recipe cost", width = 90,  justify = "RIGHT" },
      { key = "profit",      title = "Profit each", width = 90,  justify = "RIGHT" },
      { key = "payback",     title = "Pays back",   width = 70,  justify = "RIGHT" },
      { key = "flags",       title = "Notes",       width = 68,  justify = "LEFT" },
    },
  },
  char = {
    title = "This character",
    cols = {
      { key = "name",   title = "Recipe", width = 190, justify = "LEFT", icon = true },
      { key = "cost",   title = "Cost",   width = 84,  justify = "RIGHT" },
      { key = "price",  title = "Sells",  width = 84,  justify = "RIGHT" },
      { key = "profit", title = "Profit", width = 90,  justify = "RIGHT" },
      { key = "trend",  title = "7 days", width = 64,  justify = "CENTER", spark = true },
      { key = "flags",  title = "Notes",  width = 70,  justify = "LEFT" },
    },
  },
  cooldowns = {
    title = "Profession cooldowns",
    cols = {
      { key = "char",   title = "Character",    width = 100, justify = "LEFT" },
      { key = "label",  title = "Cooldown",     width = 160, justify = "LEFT" },
      { key = "ready",  title = "Ready",        width = 86,  justify = "LEFT" },
      { key = "best",   title = "Best use now", width = 150, justify = "LEFT" },
      { key = "profit", title = "Profit",       width = 86,  justify = "RIGHT" },
    },
  },
  deals = {
    title = "Deals: reagents under their usual price",
    cols = {
      { key = "name",  title = "Reagent",    width = 196, justify = "LEFT", icon = true },
      { key = "now",   title = "Listed now", width = 90,  justify = "RIGHT" },
      { key = "usual", title = "Usually",    width = 90,  justify = "RIGHT" },
      { key = "under", title = "Under",      width = 66,  justify = "RIGHT" },
      { key = "qty",   title = "On the AH",  width = 76,  justify = "RIGHT" },
      { key = "trend", title = "7 days",     width = 64,  justify = "CENTER", spark = true },
    },
  },
  suffixes = {
    title = "Suffixes: what each one adds",
    cols = {
      { key = "name",       title = "Suffix",     width = 210, justify = "LEFT", icon = true },
      { key = "count",      title = "Items",      width = 62,  justify = "RIGHT" },
      { key = "premium",    title = "Premium",    width = 88,  justify = "RIGHT" },
      { key = "soldPerDay", title = "Sold / day", width = 92,  justify = "RIGHT" },
      { key = "listed",     title = "Listed",     width = 70,  justify = "RIGHT" },
      { key = "watch",      title = "Watch",      width = 60,  justify = "CENTER" },
    },
  },
  hidden = {
    title = "Hidden crafts",
    cols = {
      { key = "name",       title = "Craft",      width = 262, justify = "LEFT", icon = true },
      { key = "profession", title = "Profession", width = 140, justify = "LEFT" },
      { key = "hiddenAt",   title = "Hidden",     width = 180, justify = "LEFT" },
    },
  },
}

local window, footer, scanButton, searchBox, charButton, profButton, trustCheck, lockedCheck, readyCheck
local plaques, detail, cdDetail
local readyOnly = false   -- "Ready only" on the Cooldowns tab, not saved
local cdTicker
local tabs = {}
local panes = {}
local selected = {}
local currentView = "plan"

-- This character's learned recipes, priced and sorted by profit (unknown last).
function ns.BuildList()
  ns.BuildCraftIndex()
  local c = ns.GetCharacter()
  local list = {}
  if not c then return list end
  for profName, p in pairs(c.professions or {}) do
    for recipeID, r in pairs(p.recipes or {}) do
      if r.learned and not ns.IsHidden(recipeID) then
        local priced = ns.PriceRecipe(r)
        priced.recipeID = recipeID
        priced.recipe = r
        priced.name = r.name or "?"
        priced.profession = profName
        priced.output = r.output
        if r.cdLen then
          local left = ns.CooldownLeft(r)
          table.insert(priced.flags, left > 0 and ("cd " .. ns.FormatCooldown(left)) or "cd ready")
        end
        list[#list + 1] = priced
      end
    end
  end
  table.sort(list, function(a, b)
    if a.profit and b.profit then return a.profit > b.profit end
    if a.profit then return true end
    if b.profit then return false end
    return a.name < b.name
  end)
  return list
end

local function ItemName(itemID)
  if C_Item and type(C_Item.GetItemNameByID) == "function" then
    local ok, name = pcall(C_Item.GetItemNameByID, itemID)
    if ok and name then return name end
  end
  return "item " .. tostring(itemID)
end

local STATUS_TEXT = {
  own = "|cff40ff40on hand|r",
  alt = "|cffffd100on another character|r",
  buy = "|cffff8040buy|r",
}

local function StatusText(rg)
  if rg.status == "craft" then return "|cff60c0ffcraft (" .. (rg.craftBy or "?") .. ")|r" end
  return STATUS_TEXT[rg.status] or ""
end

-- Colors a name by the item's rarity, the way bags and the AH do. White when
-- the item hasn't loaded yet.
local function QualityColor(itemID)
  if not itemID then return 1, 1, 1 end
  local q
  if C_Item and type(C_Item.GetItemQualityByID) == "function" then
    local ok, v = pcall(C_Item.GetItemQualityByID, itemID)
    if ok then q = v end
  end
  if not q and ns.ItemInfo then
    local _, _, v = ns.ItemInfo(itemID)
    q = v
  end
  if type(q) ~= "number" then return 1, 1, 1 end
  if C_Item and type(C_Item.GetItemQualityColor) == "function" then
    local ok, r, g, b = pcall(C_Item.GetItemQualityColor, q)
    if ok and r then return r, g, b end
  end
  local c = ITEM_QUALITY_COLORS and ITEM_QUALITY_COLORS[q]
  if c then return c.r, c.g, c.b end
  return 1, 1, 1
end

ns.QualityColor = QualityColor

local function SetName(cell, name, itemID)
  cell:SetText(name)
  cell:SetTextColor(QualityColor(itemID))
end

-- Starts the tooltip with the game's own item tooltip, then a Goldsmith
-- heading for our lines. Falls back to just the name if the item won't load.
local function StartTooltip(row, itemID, name)
  GameTooltip:SetOwner(row, "ANCHOR_RIGHT")
  local shown = false
  if itemID and type(GameTooltip.SetItemByID) == "function" then
    shown = pcall(GameTooltip.SetItemByID, GameTooltip, itemID)
  end
  if shown then
    GameTooltip:AddLine(" ")
    GameTooltip:AddLine("Goldsmith", 1, 0.82, 0)
  else
    GameTooltip:AddLine(name or "?")
  end
end

-- Whole auction house figures from the optional helper, when installed.
local function AddMarketLines(itemID)
  local m = itemID and ns.Market and ns.Market(itemID)
  if not m then return end
  GameTooltip:AddLine(" ")
  GameTooltip:AddLine("Whole auction house (Goldsmith Helper)", 1, 0.82, 0)
  GameTooltip:AddDoubleLine("Listed now", m.qty .. (m.min and (" from " .. ns.FormatMoney(m.min)) or ""), 1, 1, 1, 1, 1, 1)
  if m.usual then
    GameTooltip:AddDoubleLine("Usual price", ns.FormatMoney(m.usual) .. ", " .. m.days .. (m.days == 1 and " day" or " days"), 1, 1, 1, 1, 1, 1)
  end
  local demand = ns.MarketDemand(itemID)
  if m.soldPerDay then
    local word = demand == "hot" and "|cff40ff40hot|r, " or (demand == "slow" and "|cffff8040slow|r, " or "")
    GameTooltip:AddDoubleLine("Sold per day", word .. string.format("about %.1f", m.soldPerDay), 1, 1, 1, 1, 1, 1)
    GameTooltip:AddLine("An estimate from listings that vanish early. Cancelled ones look the same.", 0.6, 0.6, 0.6, true)
  end
end
ns.AddMarketLines = AddMarketLines

-- Cooldown and sales lines shared by the plan tooltip.
local function AddPlanLines(e)
  if e.cooldown then
    GameTooltip:AddLine(" ")
    GameTooltip:AddDoubleLine("Cooldown", ns.FormatCooldown(e.cooldown) .. ", " .. ns.CooldownSourceText(e), 1, 1, 1, 1, 1, 1)
    local names = {}
    for _, ch in ipairs(e.readyChars or {}) do names[#names + 1] = ch.name or "?" end
    if #names > 0 then
      GameTooltip:AddDoubleLine("Ready now", table.concat(names, ", "), 1, 1, 1, 0.3, 1, 0.3)
    end
    if e.nextReady then
      GameTooltip:AddDoubleLine("Next ready", e.nextReady.name .. " in " .. ns.FormatCooldown(e.nextReady.left), 1, 1, 1, 1, 0.82, 0)
    end
    if e.sharedWith then
      GameTooltip:AddLine("Transmutes share one cooldown, and " .. e.sharedWith .. " pays more, so it gets the ready characters first", 0.8, 0.8, 0.8, true)
    end
    GameTooltip:AddLine("Counted as one craft per character per cooldown, not per day", 0.6, 0.6, 0.6, true)
  end
  GameTooltip:AddLine(" ")
  GameTooltip:AddDoubleLine("Your sales, 30 days", ns.SalesSummary(e.sales), 1, 1, 1, 0.9, 0.9, 0.9)
  if e.unitsSource == "sales" then
    GameTooltip:AddDoubleLine("Crafts per day", e.units .. ", from what you actually sell", 1, 1, 1, 0.3, 1, 0.3)
  elseif e.unitsSource == "market" then
    GameTooltip:AddDoubleLine("Crafts per day", e.units .. ", your share of what sells on the AH", 1, 1, 1, 0.5, 0.8, 1)
  elseif e.unitsSource == "setting" then
    GameTooltip:AddDoubleLine("Crafts per day", e.units .. ", your setting until sales build up", 1, 1, 1, 0.8, 0.8, 0.8)
  end
  AddMarketLines(e.output)
end

local function ShowPlanTooltip(row)
  local e = row.entry
  if not e then return end
  StartTooltip(row, e.output, e.name)
  GameTooltip:AddDoubleLine("Crafter", e.crafter, 1, 1, 1, 1, 1, 1)
  if #e.others > 0 then
    GameTooltip:AddDoubleLine("Also known by", table.concat(e.others, ", "), 1, 1, 1, 1, 1, 1)
  end
  GameTooltip:AddDoubleLine("Cost / sells", ns.FormatMoney(e.cost) .. " / " .. ns.FormatMoney(e.price), 1, 1, 1, 1, 1, 1)
  GameTooltip:AddDoubleLine("Profit per craft", ns.FormatMoney(e.profit), 1, 1, 1, 1, 1, 1)
  GameTooltip:AddDoubleLine("Time per craft", ns.FormatDuration(e.minutes * 60 / e.units), 1, 1, 1, 1, 1, 1)
  if e.craftSec then
    GameTooltip:AddDoubleLine("  of that, casting", ns.FormatDuration(e.craftSec / e.units), 0.8, 0.8, 0.8, 0.8, 0.8, 0.8)
    if e.castGuessed then
      GameTooltip:AddLine("  some cast times unknown, " .. ns.db.settings.castDefault .. "s each assumed", 0.6, 0.6, 0.6)
    end
  end
  GameTooltip:AddDoubleLine("Gold per minute", ns.FormatMoney(e.perMin), 1, 1, 1, 1, 1, 1)
  GameTooltip:AddLine("Time includes a share of buying and setup, so it's an average over " .. e.units .. " crafts", 0.6, 0.6, 0.6, true)
  AddPlanLines(e)
  GameTooltip:AddLine(" ")
  GameTooltip:AddLine("Reagents per craft")
  for _, rg in ipairs(e.reagents) do
    GameTooltip:AddDoubleLine(rg.qty .. " x " .. ItemName(rg.itemID), StatusText(rg), 1, 1, 1)
  end
  GameTooltip:AddLine(" ")
  GameTooltip:AddLine("Click: price history, your sales and Hide. Right-click: shopping list", 0.6, 0.8, 1)
  GameTooltip:Show()
end

local function ShowRecipeTooltip(row)
  local e = row.entry
  if not e then return end
  -- The recipe item's own tooltip, which also shows what it makes.
  StartTooltip(row, e.listingItem, e.name)
  GameTooltip:AddDoubleLine("Learn on", e.char, 1, 1, 1, 1, 1, 1)
  GameTooltip:AddDoubleLine("Recipe cost", ns.FormatMoney(e.recipePrice), 1, 1, 1, 1, 1, 1)
  GameTooltip:AddDoubleLine("Profit each craft", ns.FormatMoney(e.profit), 1, 1, 1, 1, 1, 1)
  if not e.canLearn then
    GameTooltip:AddLine(e.char .. " needs more skill before learning this", 1, 0.4, 0.4)
  end
  GameTooltip:AddDoubleLine("Pays for itself after", e.payback == 1 and "1 craft" or (e.payback .. " crafts"), 1, 1, 1, 1, 1, 1)
  if e.cooldown then
    GameTooltip:AddLine(string.format("Has a %s cooldown (assumed), so that's about %s on one character",
      ns.FormatCooldown(e.cooldown), ns.FormatCooldown(e.cooldown * e.payback)), 1, 0.82, 0, true)
  end
  GameTooltip:AddLine(" ")
  GameTooltip:AddLine("Click: price history and Hide. Right-click: shopping list for the recipe and reagents", 0.6, 0.8, 1)
  GameTooltip:Show()
end

local function ShowCharTooltip(row)
  local e = row.entry
  if not e then return end
  StartTooltip(row, e.output, e.name)
  GameTooltip:AddDoubleLine("Cost / sells", ns.FormatMoney(e.cost) .. " / " .. ns.FormatMoney(e.price), 1, 1, 1, 1, 1, 1)
  GameTooltip:AddDoubleLine("Profit each", ns.FormatMoney(e.profit), 1, 1, 1, 1, 1, 1)
  local r = e.recipe
  if r and r.cdLen then
    local left = ns.CooldownLeft(r)
    GameTooltip:AddDoubleLine("Cooldown", ns.FormatCooldown(r.cdLen) .. ", " .. ns.CooldownSourceText(r), 1, 1, 1, 1, 1, 1)
    GameTooltip:AddDoubleLine("Ready", left > 0 and ("in " .. ns.FormatCooldown(left)) or "now", 1, 1, 1, 1, 1, 1)
  end
  GameTooltip:AddDoubleLine("Your sales, 30 days", ns.SalesSummary(ns.SalesStats(e.output)), 1, 1, 1, 0.9, 0.9, 0.9)
  AddMarketLines(e.output)
  GameTooltip:AddLine(" ")
  GameTooltip:AddLine("Click: price history, your sales and Hide", 0.6, 0.8, 1)
  GameTooltip:Show()
end

local function ShowDealTooltip(row)
  local e = row.entry
  if not e then return end
  StartTooltip(row, e.itemID, e.name)
  GameTooltip:AddDoubleLine("Listed now", ns.FormatMoney(e.now), 1, 1, 1, 0.3, 1, 0.3)
  GameTooltip:AddDoubleLine(e.early and "Middle of today's listings" or "Usually", ns.FormatMoney(e.usual), 1, 1, 1, 1, 1, 1)
  if e.early then
    GameTooltip:AddLine("Price history is under 3 days old, so this compares with today's listings only", 1, 0.82, 0, true)
  end
  GameTooltip:AddLine("Used in " .. table.concat(e.crafts, ", "), 0.8, 0.8, 0.8, true)
  AddMarketLines(e.itemID)
  GameTooltip:AddLine(" ")
  GameTooltip:AddLine("Prices are from the helper's last snapshot, so check the AH before buying", 0.6, 0.6, 0.6, true)
  GameTooltip:AddLine("Right-click: shopping list for every deal", 0.6, 0.8, 1)
  GameTooltip:Show()
end

local function ShowSuffixTooltip(row)
  local e = row.entry
  if not e then return end
  GameTooltip:SetOwner(row, "ANCHOR_RIGHT")
  GameTooltip:AddLine(e.suffix, 1, 0.82, 0)
  GameTooltip:AddLine("Best sellers carrying it", 1, 1, 1)
  for i = 1, math.min(6, #e.items) do
    local it = e.items[i]
    local right = ns.FormatMoney(it.price)
    if it.soldPerDay then right = right .. string.format(", %.1f/day", it.soldPerDay) end
    GameTooltip:AddDoubleLine(it.name, right, 0.9, 0.9, 0.9, 1, 1, 1)
  end
  GameTooltip:AddLine(" ")
  GameTooltip:AddLine("Premium compares these items with each item's overall price, all versions together", 0.6, 0.6, 0.6, true)
  GameTooltip:AddLine("Right-click: watch or stop watching this suffix", 0.6, 0.8, 1)
  GameTooltip:Show()
end

local function ShowHiddenTooltip(row)
  local e = row.entry
  if not e then return end
  StartTooltip(row, e.output, e.name)
  GameTooltip:AddDoubleLine("Hidden", e.hiddenAt and ns.TimeAgo(e.hiddenAt) or "?", 1, 1, 1, 1, 1, 1)
  GameTooltip:AddLine("Hidden crafts stay out of the Gold Plan, Recipes to buy and This character", 0.8, 0.8, 0.8, true)
  GameTooltip:AddLine(" ")
  GameTooltip:AddLine("Right-click, or select it and press Unhide, to bring it back", 0.6, 0.8, 1)
  GameTooltip:Show()
end

local function ShowCooldownTooltip(row)
  local e = row.entry
  if not e then return end
  GameTooltip:SetOwner(row, "ANCHOR_RIGHT")
  GameTooltip:AddLine(e.char .. ", " .. e.label, 1, 0.82, 0)
  if e.len then
    GameTooltip:AddDoubleLine("Cooldown", ns.FormatCooldown(e.len) .. ", " .. ns.CooldownSourceText(e), 1, 1, 1, 1, 1, 1)
  end
  if e.ready == nil then
    GameTooltip:AddLine("Open this profession on " .. e.char .. " so Goldsmith can read the timer.", 0.7, 0.7, 0.7, true)
  elseif e.left == 0 then
    GameTooltip:AddDoubleLine("Ready", "now", 1, 1, 1, 0.3, 1, 0.3)
  else
    GameTooltip:AddDoubleLine("Ready", "in " .. ns.FormatCooldown(e.left), 1, 1, 1, 1, 1, 1)
  end
  if e.members and #e.members > 1 then
    GameTooltip:AddLine(" ")
    GameTooltip:AddLine("These share one timer, best paying first", 1, 0.82, 0)
    for _, m in ipairs(e.members) do
      GameTooltip:AddDoubleLine(m.name or "?", m.profit and ns.FormatMoney(m.profit) or "no price", 0.4, 0.8, 1, 1, 1, 1)
    end
  end
  GameTooltip:Show()
end

-- Drawing helpers ----------------------------------------------------------

local BACKDROP = BackdropTemplateMixin and "BackdropTemplate" or nil

-- A dark inset panel with a thin gold edge, used for plaques and both panes.
local function Panel(parent, name)
  local f = CreateFrame("Frame", name, parent, BACKDROP)
  if f.SetBackdrop then
    f:SetBackdrop({
      bgFile = "Interface\\ChatFrame\\ChatFrameBackground",
      edgeFile = "Interface\\Tooltips\\UI-Tooltip-Border",
      tile = true, tileSize = 16, edgeSize = 14,
      insets = { left = 3, right = 3, top = 3, bottom = 3 },
    })
    f:SetBackdropColor(0.06, 0.045, 0.03, 0.85)
    f:SetBackdropBorderColor(GOLD[1], GOLD[2], GOLD[3], 0.9)
  else
    local bg = f:CreateTexture(nil, "BACKGROUND")
    bg:SetAllPoints()
    bg:SetColorTexture(0.06, 0.045, 0.03, 0.85)
  end
  return f
end

local function ItemIcon(itemID)
  if itemID then
    if C_Item and type(C_Item.GetItemIconByID) == "function" then
      local ok, icon = pcall(C_Item.GetItemIconByID, itemID)
      if ok and icon then return icon end
    end
    if type(GetItemIcon) == "function" then
      local ok, icon = pcall(GetItemIcon, itemID)
      if ok and icon then return icon end
    end
  end
  return "Interface\\Icons\\INV_Misc_QuestionMark"
end

-- An icon with a rarity colored edge. Returns a table with :Set(itemID).
local function IconButton(parent, size)
  local holder = CreateFrame("Frame", nil, parent)
  holder:SetSize(size, size)
  local tex = holder:CreateTexture(nil, "ARTWORK")
  tex:SetAllPoints()
  tex:SetTexCoord(0.07, 0.93, 0.07, 0.93)
  local edge = holder:CreateTexture(nil, "OVERLAY")
  edge:SetTexture("Interface\\Common\\WhiteIconFrame")
  edge:SetAllPoints()
  holder.tex, holder.edge = tex, edge
  function holder.Set(self, itemID)
    self.tex:SetTexture(ItemIcon(itemID))
    self.edge:SetVertexColor(ns.QualityColor(itemID))
  end
  return holder
end

-- Short money for chart labels: 12.5g, 40s, 7c.
local function ShortMoney(copper)
  if not copper then return "" end
  if copper >= 100000 then return string.format("%d|cffffd100g|r", math.floor(copper / 10000 + 0.5)) end
  if copper >= 10000 then return string.format("%.1f|cffffd100g|r", copper / 10000) end
  if copper >= 100 then return string.format("%d|cffc7c7cfs|r", math.floor(copper / 100 + 0.5)) end
  return string.format("%d|cffeda55fc|r", math.floor(copper + 0.5))
end
ns.ShortMoney = ShortMoney

local function Percent(change)
  if not change then return "" end
  local pct = change * 100
  local color = pct >= 0 and "|cff40ff40+" or "|cffff6060"
  return string.format("%s%.1f%%|r", color, pct)
end

local function NewLine(parent, layer)
  if type(parent.CreateLine) ~= "function" then return nil end
  local line = parent:CreateLine(nil, layer or "ARTWORK")
  if line and line.SetThickness then line:SetThickness(1.5) end
  return line
end

local function PlaceLine(line, parent, x1, y1, x2, y2, r, g, b, a)
  if not line then return end
  line:SetStartPoint("BOTTOMLEFT", parent, x1, y1)
  line:SetEndPoint("BOTTOMLEFT", parent, x2, y2)
  line:SetColorTexture(r, g, b, a or 1)
  line:Show()
end

-- Points with a price, from a DailySeries, as { i, v }.
local function Points(series)
  local pts = {}
  for i, s in ipairs(series) do
    if s.median then pts[#pts + 1] = { i = i, v = s.median } end
  end
  return pts
end

local function Range(pts, extra)
  local lo, hi
  for _, p in ipairs(pts) do
    lo = (not lo or p.v < lo) and p.v or lo
    hi = (not hi or p.v > hi) and p.v or hi
  end
  if extra then
    lo = math.min(lo or extra, extra)
    hi = math.max(hi or extra, extra)
  end
  return lo, hi
end

-- Small trend line inside a table row.
local function CreateSpark(row, x, width)
  local spark = CreateFrame("Frame", nil, row)
  spark:SetSize(width - 14, 14)
  spark:SetPoint("LEFT", x + 6, 0)
  spark.lines = {}
  for i = 1, DAYS - 1 do spark.lines[i] = NewLine(spark) end
  spark.text = spark:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
  spark.text:SetPoint("CENTER")
  return spark
end

local function DrawSpark(spark, itemID)
  for _, l in ipairs(spark.lines) do if l then l:Hide() end end
  local pts = Points(itemID and ns.DailySeries(itemID, DAYS) or {})
  if #pts < 2 then
    spark.text:SetText(#pts == 1 and "1 day" or "none yet")
    spark.text:Show()
    return
  end
  spark.text:Hide()
  local w, h = spark:GetWidth() or 50, spark:GetHeight() or 14
  local lo, hi = Range(pts)
  local up = pts[#pts].v >= pts[1].v
  local r, g, b = 0.3, 1, 0.3
  if not up then r, g, b = 1, 0.4, 0.4 end
  local function XY(p)
    local y = hi > lo and (p.v - lo) / (hi - lo) * h or h / 2
    return (p.i - 1) / (DAYS - 1) * w, y
  end
  for k = 1, #pts - 1 do
    local x1, y1 = XY(pts[k])
    local x2, y2 = XY(pts[k + 1])
    PlaceLine(spark.lines[k], spark, x1, y1, x2, y2, r, g, b)
  end
end

-- Filters ------------------------------------------------------------------

local TRUST_FLAGS = { ["new"] = true, ["no price"] = true, ["flooded"] = true, ["old price"] = true, ["today only"] = true }

local function Options(kind)
  local seen, list = {}, {}
  for _, c in pairs(ns.db.characters) do
    if kind == "char" then
      if c.name and not seen[c.name] then seen[c.name] = true; list[#list + 1] = c.name end
    else
      for profName, p in pairs(c.professions or {}) do
        if p.recipes and next(p.recipes) and not seen[profName] then
          seen[profName] = true
          list[#list + 1] = profName
        end
      end
    end
  end
  table.sort(list)
  return list
end

-- Moves a filter to the next (or previous) choice; nil means All.
local function Cycle(key, kind, back)
  local list = Options(kind)
  local f = ns.db.filters
  local pos = 0
  for i, v in ipairs(list) do if v == f[key] then pos = i end end
  pos = pos + (back and -1 or 1)
  if pos > #list then pos = 0 elseif pos < 0 then pos = #list end
  f[key] = list[pos]
end

function ns.PassesFilters(e, view)
  local f = ns.db.filters
  if view == "cooldowns" then
    if f.search and f.search ~= "" then
      local q = f.search:lower()
      if not ((e.char or ""):lower():find(q, 1, true) or (e.label or ""):lower():find(q, 1, true)) then return false end
    end
    if f.char and e.char ~= f.char then return false end
    if readyOnly and not (e.ready and e.left == 0) then return false end
    return true
  end
  if f.search and f.search ~= "" then
    if not (e.name or ""):lower():find(f.search:lower(), 1, true) then return false end
  end
  local market = view == "deals" or view == "suffixes"
  if f.char and not market and view ~= "char" and view ~= "hidden" and (e.crafter or e.char) ~= f.char then return false end
  if f.prof and not market and e.profession ~= f.prof then return false end
  if f.trusted then
    for _, flag in ipairs(e.flags or {}) do
      if TRUST_FLAGS[flag] then return false end
    end
  end
  return true
end

-- The "hide the small stuff" limits from Settings. Crafts with no known
-- profit always pass, and so do cooldown crafts, which are free once per cooldown.
function ns.PassesLimits(e, view)
  if view ~= "plan" and view ~= "char" and view ~= "recipes" then return true end
  if e.cooldown or (e.recipe and e.recipe.cdLen) then return true end
  local S = ns.db.settings
  local minProfit, minPerHour = S.minProfit or 0, S.minPerHour or 0
  if minProfit > 0 and e.profit and e.profit < minProfit then return false end
  if view ~= "recipes" and minPerHour > 0 and e.perMin and e.perMin * 60 < minPerHour then return false end
  return true
end

-- Returns what to show, how many there were, and how many the limits took out.
local function Filter(list, view)
  local out, limited = {}, 0
  for _, e in ipairs(list) do
    if ns.PassesFilters(e, view) then
      if ns.PassesLimits(e, view) then out[#out + 1] = e else limited = limited + 1 end
    end
  end
  return out, #list, limited
end
ns.FilterList = Filter

-- Plaques -------------------------------------------------------------------

local function Plaque(index, heading)
  local w = (WIDTH - 36 - 20) / 3
  local p = Panel(window)
  p:SetSize(w, 66)
  p:SetPoint("TOPLEFT", 18 + (index - 1) * (w + 10), TOP_PLAQUES)
  p.heading = p:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
  p.heading:SetPoint("TOPLEFT", 10, -8)
  p.heading:SetText(heading)
  p.big = p:CreateFontString(nil, "OVERLAY", "GameFontHighlightLarge")
  p.big:SetPoint("TOPLEFT", 10, -22)
  p.big:SetWidth(w - 20)
  p.big:SetJustifyH("LEFT")
  p.big:SetWordWrap(false)
  p.sub = p:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  p.sub:SetPoint("TOPLEFT", 10, -42)
  p.sub:SetWidth(w - 20)
  p.sub:SetJustifyH("LEFT")
  p.sub:SetWordWrap(false)
  p:EnableMouse(true)
  p:SetScript("OnLeave", function() GameTooltip:Hide() end)
  return p
end

local function Hint(owner, ...)
  GameTooltip:SetOwner(owner, "ANCHOR_BOTTOM")
  for i = 1, select("#", ...) do
    local line = select(i, ...)
    if i == 1 then GameTooltip:AddLine(line, 1, 0.82, 0) else GameTooltip:AddLine(line, 1, 1, 1, true) end
  end
  GameTooltip:Show()
end

local function CreatePlaques()
  plaques = {}
  local best = Plaque(1, "BEST CRAFT TODAY")
  best.icon = IconButton(best, 36)
  best.icon:SetPoint("TOPRIGHT", -10, -14)
  best.big:SetWidth(best:GetWidth() and best:GetWidth() - 66 or 220)
  best.sub:SetWidth(best:GetWidth() and best:GetWidth() - 66 or 220)
  best:SetScript("OnEnter", function(self)
    Hint(self, "Best craft today", "Your highest gold per hour across every character. Click to find it in the Gold Plan.")
  end)
  best:SetScript("OnMouseUp", function(self)
    if self.entry then
      selected.plan = ns.EntryKey(self.entry)
      ns.ShowWindow("plan")
    end
  end)
  plaques.best = best

  local market = Plaque(2, "MARKET MOMENTUM")
  market:SetScript("OnEnter", function(self)
    Hint(self, "Market momentum",
      "Profit waiting is what your top 10 crafts make if you craft each one your daily amount today. Cooldown crafts count once per ready character.",
      "The percentage compares today's prices with their 7 day median, averaged over your profitable crafts.")
  end)
  plaques.market = market

  local scan = Plaque(3, "LAST SCAN")
  scan:SetScript("OnEnter", function(self)
    Hint(self, "Last scan", "Open the auction house and run an Auctionator full scan to refresh prices. Each scan adds to the price history.")
  end)
  plaques.scan = scan
end

-- Average price change of the plan's outputs against their week median.
-- Cheap items swing by big percentages over a few copper, so items under the
-- "ignore price moves" floor stay out of it.
function ns.Momentum(plan)
  local sum, n = 0, 0
  local floor = ns.db.settings.minMovePrice or 0
  for _, e in ipairs(plan) do
    local change = ns.PriceChange(e.output)
    local now = e.output and (ns.CurrentPrice(e.output) or ns.WorkingPrice(e.output))
    if change and not (floor > 0 and now and now < floor) then sum = sum + change; n = n + 1 end
  end
  return sum, n
end

local function FillPlaques(plan)
  local best = plaques.best
  local top
  for _, e in ipairs(plan) do
    if e.waitUnits ~= 0 then top = e; break end
  end
  best.entry = top
  if top then
    best.icon:Set(top.output)
    best.icon:Show()
    best.big:SetText(top.name)
    best.big:SetTextColor(ns.QualityColor(top.output))
    best.sub:SetText(string.format("%s per hour  ||  %s (%s)", ns.FormatMoney(top.perMin * 60),
      top.crafter, top.profession or "?"))
  else
    best.icon:Hide()
    best.big:SetText("Nothing profitable yet")
    best.big:SetTextColor(0.7, 0.7, 0.7)
    best.sub:SetText("Open each profession, then scan the AH")
  end

  local market = plaques.market
  local waiting = 0
  for i = 1, math.min(10, #plan) do waiting = waiting + plan[i].profit * (plan[i].waitUnits or plan[i].units) end
  local sum, n = ns.Momentum(plan)
  market.big:SetText(ns.FormatMoney(waiting) .. " |cffbbbbbbprofit waiting|r")
  if n > 0 then
    market.sub:SetText(string.format("%s vs week median across %d craft%s", Percent(sum / n), n, n == 1 and "" or "s"))
  else
    market.sub:SetText("|cff999999Trend shows after your first scans|r")
  end

  local scan = plaques.scan
  scan.big:SetText(ns.TimeAgo(ns.db.lastRecorded))
  local linked = ns.HasAuctionator() and "|cff40ff40Auctionator linked|r" or "|cffff6060Auctionator not loaded|r"
  scan.sub:SetText(string.format("%d prices this week  ||  %s", ns.PricesThisWeek(), linked))
end

-- Detail panel: price history for the selected craft -------------------------

local CHART_W, CHART_H = PANEL_W - 70, 110

-- Money without copper once it's over a gold, so values fit two columns.
local function MidMoney(c)
  if c == nil then return "?" end
  if math.abs(c) < 10000 then return ns.FormatMoney(c) end
  local sign = c < 0 and "-" or ""
  c = math.abs(c)
  local g, sv = math.floor(c / 10000), math.floor((c % 10000) / 100 + 0.5)
  if sv == 100 then g, sv = g + 1, 0 end
  return sign .. g .. "|cffffd100g|r " .. sv .. "|cffc7c7cfs|r"
end
ns.MidMoney = MidMoney

local function CreateDetail()
  detail = Panel(window)
  detail:SetPoint("TOPLEFT", PANEL_X, TABLE_TOP)
  detail:SetPoint("BOTTOMRIGHT", -18, BOTTOM)

  detail.icon = IconButton(detail, 32)
  detail.icon:SetPoint("TOPLEFT", 12, -12)
  detail.name = detail:CreateFontString(nil, "OVERLAY", "GameFontNormal")
  detail.name:SetPoint("TOPLEFT", detail.icon, "TOPRIGHT", 8, -1)
  detail.name:SetWidth(PANEL_W - 64)
  detail.name:SetJustifyH("LEFT")
  detail.name:SetWordWrap(false)
  detail.caption = detail:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
  detail.caption:SetPoint("TOPLEFT", detail.name, "BOTTOMLEFT", 0, -3)
  detail.caption:SetText("7 DAY PRICE HISTORY")

  local chart = CreateFrame("Frame", nil, detail)
  chart:SetSize(CHART_W, CHART_H)
  chart:SetPoint("TOPLEFT", 54, -60)
  detail.chart = chart
  local frameBg = chart:CreateTexture(nil, "BACKGROUND")
  frameBg:SetAllPoints()
  frameBg:SetColorTexture(0, 0, 0, 0.35)

  chart.grid, chart.ylabels = {}, {}
  for i = 0, 2 do
    local g = chart:CreateTexture(nil, "BORDER")
    g:SetColorTexture(1, 1, 1, 0.08)
    g:SetSize(CHART_W, 1)
    g:SetPoint("BOTTOMLEFT", 0, i * CHART_H / 2)
    chart.grid[i + 1] = g
    local label = chart:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
    label:SetPoint("RIGHT", chart, "BOTTOMLEFT", -4, i * CHART_H / 2 + (i == 0 and 6 or 0))
    chart.ylabels[i + 1] = label
  end
  chart.xlabels = {}
  for i = 1, DAYS do
    local label = chart:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
    label:SetPoint("TOP", chart, "BOTTOMLEFT", (i - 1) / (DAYS - 1) * CHART_W, -4)
    chart.xlabels[i] = label
  end
  chart.lines, chart.dots, chart.dashes = {}, {}, {}
  for i = 1, DAYS - 1 do chart.lines[i] = NewLine(chart, "OVERLAY") end
  for i = 1, DAYS do
    local d = chart:CreateTexture(nil, "OVERLAY")
    d:SetSize(6, 6)
    d:SetColorTexture(1, 0.85, 0.4, 1)
    chart.dots[i] = d
  end
  for i = 1, 24 do
    local d = chart:CreateTexture(nil, "ARTWORK")
    d:SetSize(CHART_W / 48, 1)
    d:SetColorTexture(GOLD[1], GOLD[2], GOLD[3], 0.8)
    chart.dashes[i] = d
  end
  chart.empty = chart:CreateFontString(nil, "OVERLAY", "GameFontDisable")
  chart.empty:SetPoint("CENTER")
  chart.empty:SetWidth(CHART_W - 20)

  detail.legend = detail:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  detail.legend:SetPoint("TOPLEFT", 14, -190)
  detail.legend:SetText("|cffffd966Daily median|r     |cffd9ad40Week median (dashed)|r")

  -- Two columns of label and value pairs, placed from the panel's top.
  local half = PANEL_W / 2
  local function Pair(col, y, text)
    local x = col == 1 and 14 or half + 6
    local right = col == 1 and half - 8 or PANEL_W - 14
    local l = detail:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
    l:SetPoint("TOPLEFT", detail, "TOPLEFT", x, y)
    l:SetText(text)
    detail.lastLabel = l
    local v = detail:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
    v:SetPoint("TOPRIGHT", detail, "TOPLEFT", right, y)
    v:SetJustifyH("RIGHT")
    return v
  end
  detail.facts, detail.factLabels = {}, {}
  for i, spec in ipairs({ { 1, -208, "Today" }, { 2, -208, "Week median" }, { 1, -224, "Change" }, { 2, -224, "Scans, 7 days" } }) do
    detail.facts[i] = Pair(spec[1], spec[2], spec[3])
    detail.factLabels[i] = detail.lastLabel
  end

  detail.salesHeading = detail:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
  detail.salesHeading:SetPoint("TOPLEFT", 14, -244)
  detail.salesHeading:SetWidth(PANEL_W - 28)
  detail.salesHeading:SetJustifyH("LEFT")
  detail.sales, detail.salesLabels = {}, {}
  for _, spec in ipairs({ { "sold", 1, -260, "Sold" }, { "avg", 2, -260, "Avg sale, net" },
    { "rate", 1, -276, "Sell rate" }, { "perDay", 2, -276, "Sold per day" },
    { "unsold", 1, -292, "Unsold" }, { "real", 2, -292, "Real profit" } }) do
    detail.sales[spec[1]] = Pair(spec[2], spec[3], spec[4])
    detail.salesLabels[#detail.salesLabels + 1] = detail.lastLabel
  end


  local note = Panel(detail)
  note:SetPoint("TOPLEFT", 10, -312)
  note:SetPoint("RIGHT", detail, "RIGHT", -10, 0)
  note:SetHeight(78)
  note.heading = note:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
  note.heading:SetPoint("TOPLEFT", 10, -8)
  note.heading:SetText("MARKET NOTE")
  note.text = note:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  note.text:SetPoint("TOPLEFT", 10, -22)
  note.text:SetPoint("RIGHT", note, "RIGHT", -10, 0)
  note.text:SetJustifyH("LEFT")
  note.text:SetJustifyV("TOP")
  detail.note = note

  detail.shop = CreateFrame("Button", nil, detail, "UIPanelButtonTemplate")
  detail.shop:SetSize(120, 22)
  detail.shop:SetPoint("BOTTOMLEFT", 10, 10)
  detail.shop:SetText("Shopping list")
  detail.shop:SetScript("OnClick", function()
    local e, view = detail.entry, detail.view
    if not e then return end
    if view == "deals" then ns.ShopForDeals() return end
    ns.AskQuantity(e.name, ns.db.settings.dailyCap, function(n)
      if view == "plan" then ns.ShopForPlan(e, n) else ns.ShopForOpportunity(e, n) end
    end)
  end)

  detail.hide = CreateFrame("Button", nil, detail, "UIPanelButtonTemplate")
  detail.hide:SetSize(90, 22)
  detail.hide:SetPoint("BOTTOMRIGHT", -10, 10)
  detail.hide:SetText("Hide")
  detail.hide:SetScript("OnClick", function()
    local e, view = detail.entry, detail.view
    if e and view == "suffixes" then
      ns.ToggleWatchSuffix(e.suffix)
      ns.RefreshWindow()
      return
    end
    if not e or not e.recipeID then return end
    if view == "hidden" then ns.UnhideRecipe(e.recipeID) else ns.HideEntry(e, detail.itemID) end
    ns.RefreshWindow()
  end)
  detail.hide:SetScript("OnEnter", function(self)
    GameTooltip:SetOwner(self, "ANCHOR_TOP")
    if detail.view == "suffixes" then
      GameTooltip:AddLine("Watched suffixes stay at the top and are highlighted")
    elseif detail.view == "hidden" then
      GameTooltip:AddLine("Put this craft back in your lists")
    else
      GameTooltip:AddLine("Take this craft out of every list")
      GameTooltip:AddLine("You can bring it back from the Hidden tab", 1, 1, 1)
    end
    GameTooltip:Show()
  end)
  detail.hide:SetScript("OnLeave", function() GameTooltip:Hide() end)
end

local function ClearChart()
  local chart = detail.chart
  for _, l in ipairs(chart.lines) do if l then l:Hide() end end
  for _, d in ipairs(chart.dots) do d:Hide() end
  for _, d in ipairs(chart.dashes) do d:Hide() end
  for i = 1, DAYS do
    local t = time() - (DAYS - i) * 86400
    chart.xlabels[i]:SetText(i == DAYS and "Today" or (date and date("%a", t) or ""))
  end
  return chart
end

-- Dots joined by lines, and a dashed level across, scaled to fit.
-- floor keeps the scale from going under a value, like prices under zero.
local function PlotPoints(pts, level, label, floor)
  local chart = detail.chart
  chart.empty:Hide()
  local lo, hi = Range(pts, level)
  local pad = (hi - lo) * 0.12
  if pad == 0 then pad = math.max(math.abs(hi) * 0.1, 0.01) end
  lo, hi = lo - pad, hi + pad
  if floor then lo = math.max(floor, lo) end
  for i = 0, 2 do chart.ylabels[i + 1]:SetText(label(lo + (hi - lo) * i / 2)) end
  local function XY(i, v) return (i - 1) / (DAYS - 1) * CHART_W, (v - lo) / (hi - lo) * CHART_H end
  for k, p in ipairs(pts) do
    local x, y = XY(p.i, p.v)
    local d = chart.dots[k]
    d:ClearAllPoints()
    d:SetPoint("CENTER", chart, "BOTTOMLEFT", x, y)
    d:Show()
    if k < #pts then
      local x2, y2 = XY(pts[k + 1].i, pts[k + 1].v)
      PlaceLine(chart.lines[k], chart, x, y, x2, y2, 1, 0.85, 0.4)
    end
  end
  if level then
    local _, my = XY(1, level)
    for i, d in ipairs(chart.dashes) do
      d:ClearAllPoints()
      d:SetPoint("LEFT", chart, "BOTTOMLEFT", (i - 1) * CHART_W / 24, my)
      d:Show()
    end
  end
end

local function PctLabel(x) return string.format("%+d%%", math.floor(x * 100 + 0.5)) end

-- A suffix's premium over the plain items, day by day.
local function DrawSuffixChart(e)
  local chart = ClearChart()
  local trend = ns.SuffixTrend(e.suffix, DAYS)
  local pts = {}
  for i, d in ipairs(trend) do
    if d then pts[#pts + 1] = { i = i, v = d.premium, listed = d.listed } end
  end
  if #pts == 0 then
    for _, l in ipairs(chart.ylabels) do l:SetText("") end
    chart.empty:SetText("The trend starts with the helper's next update and adds a point each day. Press Update now in the helper, then /reload.")
    chart.empty:Show()
    return pts
  end
  PlotPoints(pts, e.premium, PctLabel)
  return pts
end

local function DrawChart(itemID)
  local chart = ClearChart()

  local series = itemID and ns.DailySeries(itemID, DAYS) or {}
  local pts = Points(series)
  local median = itemID and ns.PriceInfo(itemID)
  if #pts == 0 then
    for _, l in ipairs(chart.ylabels) do l:SetText("") end
    chart.empty:SetText("No scans recorded for this item yet. Each Auctionator scan adds a point.")
    chart.empty:Show()
    return series
  end
  PlotPoints(pts, median, ShortMoney, 0)
  return series
end

local function ItemFor(e, view)
  if not e then return nil end
  if view == "deals" then return e.itemID end
  if view == "recipes" then return e.recipe and e.recipe.output or e.listingItem end
  return e.output
end

local function Pct(x) return string.format("%d%%", math.floor(x * 100 + 0.5)) end

local function FillSales(e, itemID)
  local S = detail.sales
  local st = ns.SalesStats(itemID)
  if not st or not st.tracking then
    detail.salesHeading:SetText("YOUR SALES: open a mailbox once to start tracking")
    for _, v in pairs(S) do v:SetText("?") end
    return st
  end
  detail.salesHeading:SetText("YOUR SALES, LAST 30 DAYS")
  S.sold:SetText(st.sold)
  S.avg:SetText(MidMoney(st.avgNet))
  S.rate:SetText(st.sellRate and Pct(st.sellRate) or "?")
  if st.perDay then
    S.perDay:SetText(string.format("%.1f", st.perDay))
  else
    S.perDay:SetText("|cff999999after " .. ns.SALES_MIN_DAYS .. " days|r")
  end
  S.unsold:SetText(st.unsold)
  local cost = e.cost
  if not cost and e.recipe then cost = ns.PriceRecipe(e.recipe).cost end
  if st.avgNet and cost then
    local real = st.avgNet - cost
    S.real:SetText((real < 0 and "|cffff6060" or "|cff40ff40") .. MidMoney(real) .. "|r")
  else
    S.real:SetText("?")
  end
  st.real = st.avgNet and cost and (st.avgNet - cost)
  return st
end

local MARKET_VIEWS = { deals = true, suffixes = true }
local NO_HELPER = "This needs the optional Goldsmith Helper, which reads the whole auction house every 30 minutes. "
  .. "Goldsmith works fine without it. The README explains how to set it up."

local ITEM_LEGEND = "|cffffd966Daily median|r     |cffd9ad40Week median (dashed)|r"
local SUFFIX_LEGEND = "|cffffd966Daily premium|r     |cffd9ad40Premium now (dashed)|r"

local function FillSuffixDetail(e)
  detail.icon:Set(e.output)
  detail.icon:Show()
  detail.name:SetText(e.suffix)
  detail.name:SetTextColor(1, 0.82, 0)
  detail.caption:SetText("PREMIUM OVER THE PLAIN ITEMS, 7 DAYS")
  detail.legend:SetText(SUFFIX_LEGEND)
  local pts = DrawSuffixChart(e)
  detail.facts[1]:SetText(e.count)
  detail.facts[2]:SetText(e.premium and Percent(e.premium) or "?")
  local change
  if #pts >= 2 then change = pts[#pts].v - pts[1].v end
  detail.facts[3]:SetText(change and Percent(change) or "?")
  detail.facts[4]:SetText(e.soldPerDay and string.format("%.1f", e.soldPerDay) or "?")
  for _, v in pairs(detail.sales) do v:SetText("") end
  detail.salesHeading:SetText("")
  local text = "Not enough prices yet to compare these items with their overall price."
  if e.premium then
    text = string.format("Items %s usually sell for %s %s the same item's overall price.", e.suffix,
      Pct(math.abs(e.premium)), e.premium >= 0 and "more than" or "less than")
  end
  text = text .. string.format(" %d listed now across %d items.", e.listed or 0, e.count or 0)
  if #pts == 1 then text = text .. " The trend gets a new point each day." end
  if e.watched then text = text .. " You're watching this suffix." end
  detail.note.text:SetText(text .. " Hover the row for the best sellers.")
  detail.note.text:SetTextColor(0.9, 0.9, 0.9)
  detail.shop:Hide()
  detail.hide:SetText(e.watched and "Unwatch" or "Watch")
  detail.hide:Show()
end

-- The suffix view has no sales of yours to show.
local function SuffixMode(on)
  if not on then detail.legend:SetText(ITEM_LEGEND) end
  for _, l in ipairs(detail.salesLabels) do l:SetShown(not on) end
  detail.salesHeading:SetShown(not on)
  for _, v in pairs(detail.sales) do v:SetShown(not on) end
end

local function FillDetail(e, view)
  detail.entry, detail.view = e, view
  SuffixMode(e ~= nil and view == "suffixes")
  if detail.factLabels then
    local labels = view == "suffixes" and { "Items", "Premium now", "Change, 7 days", "Sold per day" }
      or { "Today", "Week median", "Change", "Scans, 7 days" }
    for i, l in ipairs(detail.factLabels) do l:SetText(labels[i]) end
  end
  if e and view == "suffixes" then
    detail.itemID = nil
    FillSuffixDetail(e)
    return
  end
  local itemID = ItemFor(e, view)
  detail.itemID = itemID
  if not e then
    detail.icon:Hide()
    detail.name:SetText("Nothing selected")
    detail.name:SetTextColor(0.7, 0.7, 0.7)
    detail.caption:SetText("7 DAY PRICE HISTORY")
    DrawChart(nil)
    for _, v in ipairs(detail.facts) do v:SetText("") end
    for _, v in pairs(detail.sales) do v:SetText("") end
    detail.salesHeading:SetText("YOUR SALES")
    local empty = "Click a craft on the left to see its price history."
    if view == "hidden" then
      empty = "Nothing hidden. Select any craft and press Hide to tuck it away here."
    elseif MARKET_VIEWS[view] and not ns.MarketData() then
      empty = NO_HELPER
    elseif view == "deals" then
      empty = "No reagent you use is listed well under its usual price right now."
    elseif view == "suffixes" then
      empty = "No suffixed items in the helper's data yet, or their names are still loading. Press Refresh in a moment."
    end
    detail.note.text:SetText(empty)
    detail.note.text:SetTextColor(0.8, 0.8, 0.8)
    detail.shop:Hide()
    detail.hide:Hide()
    return
  end
  detail.icon:Set(itemID)
  detail.icon:Show()
  detail.name:SetText(e.name)
  detail.name:SetTextColor(ns.QualityColor(itemID))

  -- Cooldown goes on the caption line under the name.
  local cdLen, left = e.cooldown, nil
  local r = e.recipe
  if not cdLen and r and r.cdLen then cdLen, left = r.cdLen, ns.CooldownLeft(r) end
  if e.readyChars then left = #e.readyChars > 0 and 0 or (e.nextReady and e.nextReady.left or 0) end
  if cdLen then
    local when = (left or 0) > 0 and ("ready in " .. ns.FormatCooldown(left)) or "ready now"
    if view == "recipes" then when = "assumed" end
    detail.caption:SetText("7 DAY PRICE HISTORY  ||  |cffffd100" .. ns.FormatCooldown(cdLen) .. " cooldown, " .. when .. "|r")
  else
    detail.caption:SetText("7 DAY PRICE HISTORY")
  end

  local series = DrawChart(itemID)
  local median = ns.PriceInfo(itemID)
  local week = 0
  for _, sr in ipairs(series) do week = week + (sr.n or 0) end
  detail.facts[1]:SetText(MidMoney(ns.CurrentPrice(itemID)))
  detail.facts[2]:SetText(MidMoney(median))
  detail.facts[3]:SetText(ns.PriceChange(itemID) and Percent(ns.PriceChange(itemID)) or "?")
  detail.facts[4]:SetText(week)

  local st = FillSales(e, itemID)
  local text, cr, cg, cb = ns.MarketNote(itemID)
  if st and st.sellRate and st.outcomes >= 5 and st.sellRate < 0.4 then
    text = "Only " .. Pct(st.sellRate) .. " of your listings sold, so post fewer at a time. " .. text
    cr, cg, cb = 1, 0.6, 0.2
  elseif st and st.real and st.real < 0 and st.sold >= 3 then
    text = "Your real sales come in under the cost to make it. " .. text
    cr, cg, cb = 1, 0.4, 0.4
  end
  if view == "deals" then
    text = string.format("Listed at %s, usually %s, so %s under. Used in %s. The price is from the helper's last snapshot, so check the AH before buying.",
      MidMoney(e.now), MidMoney(e.usual), Pct(e.under), table.concat(e.crafts, ", "))
    cr, cg, cb = 0.25, 1, 0.25
  end
  detail.note.text:SetText(text)
  detail.note.text:SetTextColor(cr, cg, cb)

  if view == "char" or view == "hidden" then detail.shop:Hide() else detail.shop:Show() end
  detail.shop:SetText(view == "deals" and "Shop all deals" or "Shopping list")
  detail.hide:SetText(view == "hidden" and "Unhide" or "Hide")
  if e.recipeID then detail.hide:Show() else detail.hide:Hide() end
end

-- Detail panel for the Cooldowns tab ------------------------------------------

local CD_FACTS = { "Status", "Cooldown", "Shared with", "Not shared", "Best use", "Profit", "Last used", "Needs" }
local SHARED_COLOR = "|cff66ccff" -- the same blue as shared rows in the table

local function CreateCooldownDetail()
  cdDetail = Panel(window)
  cdDetail:SetPoint("TOPLEFT", PANEL_X, TABLE_TOP)
  cdDetail:SetPoint("BOTTOMRIGHT", -18, BOTTOM)
  cdDetail.heading = cdDetail:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
  cdDetail.heading:SetPoint("TOPLEFT", 14, -12)
  cdDetail.heading:SetWidth(PANEL_W - 28)
  cdDetail.heading:SetJustifyH("LEFT")
  cdDetail.heading:SetWordWrap(false)
  cdDetail.labels, cdDetail.values = {}, {}
  for i = 1, #CD_FACTS do
    local l = cdDetail:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
    l:SetTextColor(0.75, 0.68, 0.55)
    l:SetJustifyH("LEFT")
    local v = cdDetail:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
    v:SetJustifyH("LEFT")
    v:SetWordWrap(false)
    v:SetWidth(PANEL_W - 118)
    cdDetail.labels[i], cdDetail.values[i] = l, v
  end
  local note = Panel(cdDetail)
  note:SetPoint("RIGHT", cdDetail, "RIGHT", -10, 0)
  note:SetHeight(84)
  note.heading = note:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
  note.heading:SetPoint("TOPLEFT", 10, -8)
  note.heading:SetText("MARKET NOTE")
  note.text = note:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  note.text:SetPoint("TOPLEFT", 10, -24)
  note.text:SetPoint("RIGHT", note, "RIGHT", -10, 0)
  note.text:SetJustifyH("LEFT")
  note.text:SetJustifyV("TOP")
  note.text:SetSpacing(4)
  cdDetail.note = note
  cdDetail:Hide()
end

-- "Fri 8:14 PM" or "Dec 9, 8:14 PM", in the player's own time.
local function When(t, withDate)
  local text = date(withDate and "%b %d, %I:%M %p" or "%a %I:%M %p", t)
  text = text:gsub(" 0(%d)", " %1")
  return text
end

local function Hex(r, g, b)
  return string.format("|cff%02x%02x%02x", math.floor(r * 255), math.floor(g * 255), math.floor(b * 255))
end

-- "Arcanite, Legionite, 8 essence transmutes"
local function MemberNames(members)
  local names, essences = {}, 0
  for _, m in ipairs(members or {}) do
    local n = (m.name or "?"):gsub("^Transmute: ", "")
    if n:find(" to ") then essences = essences + 1 else names[#names + 1] = n end
  end
  if essences == 1 then
    for _, m in ipairs(members) do
      local n = (m.name or "?"):gsub("^Transmute: ", "")
      if n:find(" to ") then names[#names + 1] = n end
    end
  elseif essences > 1 then
    names[#names + 1] = essences .. " essence transmutes"
  end
  return table.concat(names, ", ")
end

-- Transmutes this character knows that keep their own timer.
local function NotShared(e)
  if e.group ~= "transmute" or not e.charTable then return nil end
  local list = {}
  for _, p in pairs(e.charTable.professions or {}) do
    for _, r in pairs(p.recipes or {}) do
      if r.learned and r.cdLen and r.name and r.name:lower():find("^transmute") and not ns.CooldownGroup(r) then
        list[#list + 1] = r.name:gsub("^Transmute: ", "") .. " (" .. ns.FormatCooldown(r.cdLen) .. ")"
      end
    end
  end
  table.sort(list)
  return #list > 0 and table.concat(list, ", ") or nil
end

local function LengthText(e)
  if not e.len then return "?" end
  local text = e.len >= 7200 and (math.floor(e.len / 3600 + 0.5) .. " hours") or ns.FormatCooldown(e.len)
  local src = ns.CooldownSourceText(e)
  return src ~= "" and (text .. " (" .. src .. ")") or text
end

local function FillCooldownDetail(e, rows)
  local facts = {}
  if not e then
    cdDetail.heading:SetText("PROFESSION COOLDOWNS")
    for i = 1, #CD_FACTS do cdDetail.labels[i]:Hide(); cdDetail.values[i]:Hide() end
    cdDetail.note:SetPoint("TOPLEFT", 10, -36)
    cdDetail.note.text:SetText("No cooldowns found yet. Open each profession once on each character, and Goldsmith reads the timers.")
    cdDetail.note.text:SetTextColor(0.8, 0.8, 0.8)
    return
  end
  cdDetail.heading:SetText((e.char .. "  ||  " .. (e.shortLabel or e.label)):upper())

  if e.ready == nil then
    facts[#facts + 1] = { "Status", "|cff999999Open the profession to read it|r" }
  elseif e.left == 0 then
    facts[#facts + 1] = { "Status", "|cff40ff40Ready now|r" }
  else
    facts[#facts + 1] = { "Status", "Ready in " .. ns.FormatCooldown(e.left) .. " (" .. When(e.ready) .. ")" }
  end
  facts[#facts + 1] = { "Cooldown", LengthText(e) }
  if e.members and #e.members > 1 then
    facts[#facts + 1] = { "Shared with", SHARED_COLOR .. MemberNames(e.members) .. "|r" }
  end
  local free = NotShared(e)
  if free then facts[#facts + 1] = { "Not shared", free } end
  local best = e.bestUse or {}
  if best.name then facts[#facts + 1] = { "Best use", best.name } end
  if best.profit then facts[#facts + 1] = { "Profit", MidMoney(best.profit) .. " each" } end
  if e.lastUsed then facts[#facts + 1] = { "Last used", When(e.lastUsed, true) } end
  if e.needs and #e.needs > 0 then facts[#facts + 1] = { "Needs", table.concat(e.needs, ", ") } end

  local y = -34
  for i = 1, #CD_FACTS do
    local l, v = cdDetail.labels[i], cdDetail.values[i]
    local f = facts[i]
    if f then
      l:ClearAllPoints(); v:ClearAllPoints()
      l:SetPoint("TOPLEFT", 14, y)
      v:SetPoint("TOPLEFT", 104, y)
      l:SetText(f[1]); v:SetText(f[2])
      l:Show(); v:Show()
      y = y - 20
    else
      l:Hide(); v:Hide()
    end
  end
  cdDetail.note:SetPoint("TOPLEFT", 10, y - 10)

  local lines = {}
  if best.itemID and ns.MarketNote then
    local text, r, g, b = ns.MarketNote(best.itemID)
    if text and text ~= "" then lines[#lines + 1] = Hex(r or 1, g or 1, b or 1) .. text .. "|r" end
  end
  local nextUse = e.otherUses and e.otherUses[1]
  if nextUse then
    local n = (nextUse.name or "?"):gsub("^Transmute: ", "")
    lines[#lines + 1] = "Next best use: " .. n .. (nextUse.profit and (", " .. ns.FormatMoney(nextUse.profit)) or "") .. "."
  end
  -- The next other character whose same cooldown comes ready.
  local suffix = e.key:sub(#e.guid + 1)
  local soonest
  for _, other in ipairs(rows or {}) do
    if other.guid ~= e.guid and other.key:sub(#other.guid + 1) == suffix and other.ready and other.left > 0 then
      if not soonest or other.left < soonest.left then soonest = other end
    end
  end
  if soonest then
    local what = soonest.group and (soonest.shortLabel or soonest.label):lower() or soonest.label
    lines[#lines + 1] = string.format("%s's %s is ready in %s.", soonest.char, what, ns.FormatCooldown(soonest.left))
  end
  if #lines == 0 then lines[1] = "Nothing more to say about this one yet." end
  cdDetail.note.text:SetText(table.concat(lines, "\n"))
  cdDetail.note.text:SetTextColor(1, 1, 1)
end

-- Table rows ------------------------------------------------------------------

function ns.EntryKey(e)
  if e.key then return e.key end
  return tostring(e.recipeID or e.itemID or e.name) .. ":" .. tostring(e.crafter or e.char or "")
end

local function RowClick(self, button)
  local e = self.entry
  if not e then return end
  local view = self.pane.name
  if button == "RightButton" then
    if view == "char" or view == "cooldowns" then return end
    if view == "deals" then ns.ShopForDeals() return end
    if view == "suffixes" then
      ns.ToggleWatchSuffix(e.suffix)
      ns.RefreshWindow()
      return
    end
    if view == "hidden" then
      if e.recipeID then ns.UnhideRecipe(e.recipeID) end
      ns.RefreshWindow()
      return
    end
    ns.AskQuantity(e.name, ns.db.settings.dailyCap, function(n)
      if view == "plan" then ns.ShopForPlan(e, n) else ns.ShopForOpportunity(e, n) end
    end)
    return
  end
  selected[view] = ns.EntryKey(e)
  ns.RefreshWindow()
end

local TOOLTIPS = { plan = ShowPlanTooltip, recipes = ShowRecipeTooltip, char = ShowCharTooltip, hidden = ShowHiddenTooltip,
  deals = ShowDealTooltip, suffixes = ShowSuffixTooltip, cooldowns = ShowCooldownTooltip }

local function CreateRow(pane, index)
  local row = CreateFrame("Frame", nil, pane.content)
  row.pane = pane
  row:SetSize(CONTENT_W, ROW_HEIGHT)
  row:SetPoint("TOPLEFT", 0, -(index - 1) * ROW_HEIGHT)
  row:EnableMouse(true)
  if index % 2 == 0 then
    local bg = row:CreateTexture(nil, "BACKGROUND")
    bg:SetAllPoints()
    bg:SetColorTexture(1, 1, 1, 0.035)
  end
  row.hover = row:CreateTexture(nil, "BACKGROUND", nil, 1)
  row.hover:SetAllPoints()
  row.hover:SetColorTexture(1, 1, 1, 0.06)
  row.hover:Hide()
  row.sel = row:CreateTexture(nil, "BACKGROUND", nil, 2)
  row.sel:SetAllPoints()
  row.sel:SetColorTexture(GOLD[1], GOLD[2], GOLD[3], 0.18)
  row.sel:Hide()

  row.cells = {}
  local x = 4
  for _, col in ipairs(pane.cols) do
    if col.spark then
      row.spark = CreateSpark(row, x, col.width)
    else
      local left = x
      if col.icon then
        row.icon = IconButton(row, ROW_HEIGHT - 4)
        row.icon:SetPoint("LEFT", x, 0)
        left = x + ROW_HEIGHT + 2
      end
      local fs = row:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
      fs:SetPoint("LEFT", left, 0)
      fs:SetWidth(col.width - (left - x) - 8)
      fs:SetJustifyH(col.justify)
      fs:SetWordWrap(false)
      row.cells[col.key] = fs
    end
    x = x + col.width
  end

  local tip = TOOLTIPS[pane.name]
  row:SetScript("OnEnter", function(self) self.hover:Show(); tip(self) end)
  row:SetScript("OnLeave", function(self) self.hover:Hide(); GameTooltip:Hide() end)
  row:SetScript("OnMouseUp", RowClick)
  return row
end

local function CreatePane(name)
  local def = VIEWS[name]
  local pane = { name = name, cols = def.cols, rows = {}, headers = {} }
  local x = 26
  for _, col in ipairs(def.cols) do
    local h = window.tableBg:CreateFontString(nil, "OVERLAY", "GameFontNormal")
    h:SetPoint("TOPLEFT", window, "TOPLEFT", x, TABLE_TOP - 9)
    h:SetTextColor(1, 0.86, 0.35)
    if h.SetShadowOffset then h:SetShadowOffset(1, -1) end
    h:SetWidth(col.width - 8)
    h:SetJustifyH(col.justify)
    h:SetText(col.title)
    pane.headers[#pane.headers + 1] = h
    x = x + col.width
  end
  pane.scroll = CreateFrame("ScrollFrame", nil, window, "UIPanelScrollFrameTemplate")
  pane.scroll:SetPoint("TOPLEFT", 22, TABLE_TOP - 28)
  pane.scroll:SetPoint("BOTTOMRIGHT", window, "BOTTOMLEFT", 18 + TABLE_W - 26, BOTTOM + 6)
  pane.content = CreateFrame("Frame", nil, pane.scroll)
  pane.content:SetSize(CONTENT_W, 1)
  pane.scroll:SetScrollChild(pane.content)
  panes[name] = pane
  return pane
end

local function SetPaneShown(pane, shown)
  if shown then pane.scroll:Show() else pane.scroll:Hide() end
  for _, h in ipairs(pane.headers) do
    if shown then h:Show() else h:Hide() end
  end
end

local function UpdateToolbar()
  local f = ns.db.filters
  local settings, cooldowns = currentView == "settings", currentView == "cooldowns"
  searchBox:SetShown(not settings)
  charButton:SetShown(not settings)
  profButton:SetShown(not settings and not cooldowns)
  trustCheck:SetShown(not settings and not cooldowns)
  trustCheck.label:SetShown(not settings and not cooldowns)
  readyCheck:SetShown(cooldowns)
  readyCheck.label:SetShown(cooldowns)
  readyCheck:SetChecked(readyOnly)
  charButton:SetText("Who: " .. (f.char or "All"))
  profButton:SetText("Profession: " .. (f.prof or "All"))
  trustCheck:SetChecked(f.trusted and true or false)
  if currentView == "char" or currentView == "hidden" or MARKET_VIEWS[currentView] then charButton:Disable() else charButton:Enable() end
  if MARKET_VIEWS[currentView] then profButton:Disable() else profButton:Enable() end
end

local function CreateToolbar()
  local f = ns.db.filters
  local ok = pcall(function()
    searchBox = CreateFrame("EditBox", nil, window, "SearchBoxTemplate")
  end)
  if not ok or not searchBox then
    searchBox = CreateFrame("EditBox", nil, window, "InputBoxTemplate")
  end
  searchBox:SetSize(170, 20)
  searchBox:SetPoint("TOPLEFT", 26, TOOLBAR_Y)
  searchBox:SetAutoFocus(false)
  searchBox:SetText(f.search or "")
  searchBox:HookScript("OnTextChanged", function(self)
    local text = self:GetText() or ""
    if text ~= ns.db.filters.search then
      ns.db.filters.search = text
      ns.RefreshWindow()
    end
  end)
  searchBox:SetScript("OnEscapePressed", function(self) self:ClearFocus() end)
  searchBox:SetScript("OnEnterPressed", function(self) self:ClearFocus() end)

  local function CycleButton(width, key, kind)
    local b = CreateFrame("Button", nil, window, "UIPanelButtonTemplate")
    b:SetSize(width, 22)
    b:RegisterForClicks("LeftButtonUp", "RightButtonUp")
    b:SetScript("OnClick", function(_, button)
      Cycle(key, kind, button == "RightButton")
      ns.RefreshWindow()
    end)
    b:SetScript("OnEnter", function(self)
      GameTooltip:SetOwner(self, "ANCHOR_BOTTOM")
      GameTooltip:AddLine("Click for the next choice, right-click to go back")
      GameTooltip:Show()
    end)
    b:SetScript("OnLeave", function() GameTooltip:Hide() end)
    return b
  end
  charButton = CycleButton(130, "char", "char")
  charButton:SetPoint("LEFT", searchBox, "RIGHT", 10, 0)
  profButton = CycleButton(180, "prof", "prof")
  profButton:SetPoint("LEFT", charButton, "RIGHT", 4, 0)

  trustCheck = CreateFrame("CheckButton", nil, window, "UICheckButtonTemplate")
  trustCheck:SetSize(24, 24)
  trustCheck:SetPoint("LEFT", profButton, "RIGHT", 8, 0)
  trustCheck:SetScript("OnClick", function(self)
    ns.db.filters.trusted = self:GetChecked() and true or false
    ns.RefreshWindow()
  end)
  local label = window:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  label:SetPoint("LEFT", trustCheck, "RIGHT", 2, 0)
  label:SetText("Trusted prices only")
  trustCheck.label = label

  -- Cooldowns tab only.
  readyCheck = CreateFrame("CheckButton", nil, window, "UICheckButtonTemplate")
  readyCheck:SetSize(24, 24)
  readyCheck:SetPoint("LEFT", charButton, "RIGHT", 8, 0)
  readyCheck:SetScript("OnClick", function(self)
    readyOnly = self:GetChecked() and true or false
    ns.RefreshWindow()
  end)
  readyCheck.label = window:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  readyCheck.label:SetPoint("LEFT", readyCheck, "RIGHT", 2, 0)
  readyCheck.label:SetText("Ready only")

  window.viewTitle = window:CreateFontString(nil, "OVERLAY", "GameFontNormal")
  window.viewTitle:SetPoint("TOPRIGHT", -22, TOOLBAR_Y - 4)
  window.viewTitle:SetJustifyH("RIGHT")
end

function ns.ClearSearchBox()
  if searchBox then searchBox:SetText("") end
end

-- Bottom tabs, hanging under the frame like the game's own windows. Falls
-- back to plain buttons inside the frame if the tab template is missing.
local TAB_DEFS = {
  { "plan", "Gold Plan" }, { "recipes", "Recipes to buy" }, { "char", "This character" },
  { "cooldowns", "Cooldowns" }, { "deals", "Deals" }, { "suffixes", "Suffixes" }, { "hidden", "Hidden" }, { "settings", "Settings" },
}

local function CreateTabs()
  local prev
  for i, def in ipairs(TAB_DEFS) do
    local key, text = def[1], def[2]
    local ok, b = pcall(CreateFrame, "Button", "GoldsmithFrameTab" .. i, window, "PanelTabButtonTemplate")
    local isTab = ok and b and true or false
    if not isTab then
      b = CreateFrame("Button", nil, window, "UIPanelButtonTemplate")
      b:SetSize(110, 22)
    end
    b.isTab = isTab
    b:SetText(text)
    if isTab and type(PanelTemplates_TabResize) == "function" then pcall(PanelTemplates_TabResize, b, 0) end
    if not prev then
      b:SetPoint("TOPLEFT", window, "BOTTOMLEFT", 14, isTab and 4 or -2)
    else
      b:SetPoint("LEFT", prev, "RIGHT", isTab and 2 or 4, 0)
    end
    b:SetScript("OnClick", function() ns.ShowWindow(key) end)
    tabs[key] = b
    prev = b
  end
end

local function SetTabSelected(b, on)
  if b.isTab then
    local fn = on and PanelTemplates_SelectTab or PanelTemplates_DeselectTab
    if type(fn) == "function" then pcall(fn, b) end
  else
    if on then b:Disable() else b:Enable() end
  end
end

local function CreateWindow()
  window = CreateFrame("Frame", "GoldsmithFrame", UIParent, BACKDROP)
  window:SetSize(WIDTH, HEIGHT)
  window:SetPoint("CENTER")
  window:SetMovable(true)
  window:SetClampedToScreen(true)
  window:EnableMouse(true)
  window:RegisterForDrag("LeftButton")
  window:SetScript("OnDragStart", window.StartMoving)
  window:SetScript("OnDragStop", window.StopMovingOrSizing)
  window:SetFrameStrata("HIGH")
  table.insert(UISpecialFrames, "GoldsmithFrame") -- Escape closes it

  if window.SetBackdrop then
    window:SetBackdrop({
      bgFile = "Interface\\FrameGeneral\\UI-Background-Rock",
      edgeFile = "Interface\\DialogFrame\\UI-DialogBox-Gold-Border",
      tile = true, tileSize = 256, edgeSize = 32,
      insets = { left = 11, right = 12, top = 12, bottom = 11 },
    })
  end
  local tint = window:CreateTexture(nil, "BACKGROUND", nil, 1)
  tint:SetPoint("TOPLEFT", 11, -12)
  tint:SetPoint("BOTTOMRIGHT", -12, 11)
  tint:SetColorTexture(0.09, 0.06, 0.03, window.SetBackdrop and 0.55 or 0.95)

  local banner = window:CreateTexture(nil, "ARTWORK")
  banner:SetTexture("Interface\\DialogFrame\\UI-DialogBox-Header")
  banner:SetSize(320, 64)
  banner:SetPoint("TOP", 0, 12)
  window.title = window:CreateFontString(nil, "OVERLAY", "GameFontNormal")
  window.title:SetPoint("TOP", banner, "TOP", 0, -14)
  window.title:SetText("GOLDSMITH")

  local close = CreateFrame("Button", nil, window, "UIPanelCloseButton")
  close:SetPoint("TOPRIGHT", -5, -5)
  close:SetScript("OnClick", function() window:Hide() end) -- plain hide, no panel manager
  window:SetScript("OnHide", function()
    if cdTicker then cdTicker:Cancel(); cdTicker = nil end
  end)

  local tableBg = Panel(window)
  window.tableBg = tableBg
  tableBg:SetPoint("TOPLEFT", 18, TABLE_TOP)
  tableBg:SetSize(TABLE_W, HEIGHT + TABLE_TOP - BOTTOM)
  local strip = tableBg:CreateTexture(nil, "ARTWORK")
  strip:SetPoint("TOPLEFT", 4, -4)
  strip:SetPoint("TOPRIGHT", -4, -4)
  strip:SetHeight(22)
  strip:SetColorTexture(0, 0, 0, 0.55)
  local rule = tableBg:CreateTexture(nil, "ARTWORK", nil, 1)
  rule:SetPoint("TOPLEFT", strip, "BOTTOMLEFT")
  rule:SetPoint("TOPRIGHT", strip, "BOTTOMRIGHT")
  rule:SetHeight(1)
  rule:SetColorTexture(GOLD[1], GOLD[2], GOLD[3], 0.7)

  CreatePlaques()
  CreatePane("plan")
  CreatePane("recipes")
  CreatePane("char")
  CreatePane("hidden")
  CreatePane("deals")
  CreatePane("suffixes")
  CreatePane("cooldowns")
  CreateDetail()
  CreateCooldownDetail()
  CreateToolbar()
  CreateTabs()
  if ns.CreateSettingsView then
    window.settingsView = ns.CreateSettingsView(window, {
      Panel = Panel, top = TABLE_TOP, bottom = BOTTOM, toolbarY = TOOLBAR_Y, width = WIDTH, height = HEIGHT, gold = GOLD,
    })
    window.settingsView:Hide()
  end

  scanButton = CreateFrame("Button", nil, window, "UIPanelButtonTemplate")
  scanButton:SetSize(90, 22)
  scanButton:SetPoint("BOTTOMLEFT", 18, 14)
  scanButton:SetText("Scan")
  scanButton:SetScript("OnClick", function() ns.ScanRecipes() end)

  lockedCheck = CreateFrame("CheckButton", nil, window, "UICheckButtonTemplate")
  lockedCheck:SetSize(24, 24)
  lockedCheck:SetPoint("LEFT", scanButton, "RIGHT", 6, 0)
  lockedCheck:SetScript("OnClick", function(self)
    ns.db.filters.showLocked = self:GetChecked() and true or false
    ns.RefreshWindow()
  end)
  lockedCheck:SetScript("OnEnter", function(self)
    GameTooltip:SetOwner(self, "ANCHOR_TOP")
    GameTooltip:AddLine("Also show recipes your characters need more skill for")
    GameTooltip:Show()
  end)
  lockedCheck:SetScript("OnLeave", function() GameTooltip:Hide() end)
  lockedCheck.label = window:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  lockedCheck.label:SetPoint("LEFT", lockedCheck, "RIGHT", 2, 0)
  lockedCheck.label:SetText("Show locked")

  footer = window:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
  footer:SetJustifyH("LEFT")
  footer:SetWordWrap(false)

  local refresh = CreateFrame("Button", nil, window, "UIPanelButtonTemplate")
  refresh:SetSize(80, 22)
  refresh:SetPoint("BOTTOMRIGHT", -18, 14)
  refresh:SetText("Refresh")
  refresh:SetScript("OnClick", function() ns.RefreshWindow() end)

  local crafting = CreateFrame("Button", nil, window, "UIPanelButtonTemplate")
  crafting:SetSize(130, 22)
  crafting:SetPoint("RIGHT", refresh, "LEFT", -6, 0)
  crafting:SetText("Crafting assistant")
  crafting:SetScript("OnClick", function() ns.ToggleAssistant() end)
end

-- Filling the table -----------------------------------------------------------

local CELL_FILL = {
  plan = function(row, e)
    SetName(row.cells.name, e.name, e.output)
    row.icon:Set(e.output)
    row.cells.crafter:SetText(e.crafter)
    row.cells.profit:SetText(ns.FormatMoney(e.profit))
    row.cells.perHour:SetText(ns.FormatMoney(e.perMin * 60))
    DrawSpark(row.spark, e.output)
    row.cells.flags:SetText(table.concat(e.flags, ", "))
  end,
  recipes = function(row, e)
    local item = e.recipe and e.recipe.output or e.listingItem
    SetName(row.cells.name, e.name, item)
    row.icon:Set(item)
    row.cells.char:SetText(e.char)
    row.cells.recipePrice:SetText(ns.FormatMoney(e.recipePrice))
    row.cells.profit:SetText(ns.FormatMoney(e.profit))
    row.cells.payback:SetText(e.payback == 1 and "1 craft" or (e.payback .. " crafts"))
    row.cells.flags:SetText(table.concat(e.flags, ", "))
  end,
  char = function(row, e)
    SetName(row.cells.name, e.name, e.output)
    row.icon:Set(e.output)
    row.cells.cost:SetText(ns.FormatMoney(e.cost))
    row.cells.price:SetText(ns.FormatMoney(e.price))
    local profit = ns.FormatMoney(e.profit)
    if e.profit and e.profit < 0 then profit = "|cffff6060" .. profit .. "|r" end
    row.cells.profit:SetText(profit)
    DrawSpark(row.spark, e.output)
    row.cells.flags:SetText(table.concat(e.flags, ", "))
  end,
  deals = function(row, e)
    SetName(row.cells.name, e.name, e.itemID)
    row.icon:Set(e.itemID)
    row.cells.now:SetText(ns.FormatMoney(e.now))
    row.cells.usual:SetText(ns.FormatMoney(e.usual))
    row.cells.under:SetText("|cff40ff40" .. Pct(e.under) .. "|r")
    row.cells.qty:SetText(e.qty)
    DrawSpark(row.spark, e.itemID)
  end,
  suffixes = function(row, e)
    row.cells.name:SetText(e.suffix)
    if e.watched then row.cells.name:SetTextColor(1, 0.82, 0) else row.cells.name:SetTextColor(1, 1, 1) end
    row.icon:Set(e.output)
    row.cells.count:SetText(e.count)
    local p = e.premium and Percent(e.premium) or "?"
    if e.premium and e.premium >= 0.15 then p = "|cff40ff40" .. p .. "|r" end
    row.cells.premium:SetText(p)
    row.cells.soldPerDay:SetText(e.soldPerDay and string.format("%.1f", e.soldPerDay) or "?")
    row.cells.listed:SetText(e.listed)
    row.cells.watch:SetText(e.watched and "|cffffd100yes|r" or "")
  end,
  cooldowns = function(row, e)
    row.cells.char:SetText(e.char)
    row.cells.label:SetText(e.label)
    if e.group then row.cells.label:SetTextColor(0.4, 0.8, 1) else row.cells.label:SetTextColor(1, 1, 1) end
    if e.ready == nil then
      row.cells.ready:SetText("Open profession")
      row.cells.ready:SetTextColor(0.6, 0.6, 0.6)
    elseif e.left == 0 then
      row.cells.ready:SetText("Ready")
      row.cells.ready:SetTextColor(0.25, 1, 0.25)
    else
      row.cells.ready:SetText(ns.FormatCooldown(e.left))
      row.cells.ready:SetTextColor(1, 1, 1)
    end
    local best = e.bestUse or {}
    row.cells.best:SetText(e.ready ~= nil and (best.name or "") or "")
    row.cells.profit:SetText(best.profit and ns.FormatMoney(best.profit) or "")
  end,
  hidden = function(row, e)
    SetName(row.cells.name, e.name, e.output)
    row.icon:Set(e.output)
    row.cells.profession:SetText(e.profession or "?")
    row.cells.hiddenAt:SetText(e.hiddenAt and ns.TimeAgo(e.hiddenAt) or "?")
  end,
}

-- Fills a pane and returns shown count, total, the selected entry and how
-- many the limits in Settings took out.
local function FillPane(pane, full)
  local list, total, limited = Filter(full, pane.name)
  local key = selected[pane.name]
  local chosen
  for _, e in ipairs(list) do
    if ns.EntryKey(e) == key then chosen = e end
  end
  if not chosen then
    chosen = list[1]
    selected[pane.name] = chosen and ns.EntryKey(chosen) or nil
  end
  for i, e in ipairs(list) do
    local row = pane.rows[i] or CreateRow(pane, i)
    pane.rows[i] = row
    row.entry = e
    CELL_FILL[pane.name](row, e)
    if e == chosen then row.sel:Show() else row.sel:Hide() end
    row:Show()
  end
  for i = #list + 1, #pane.rows do pane.rows[i]:Hide() end
  pane.content:SetHeight(math.max(1, #list * ROW_HEIGHT))
  return #list, total, chosen, limited
end

local function CountCharacters()
  local n = 0
  for _ in pairs(ns.db.characters) do n = n + 1 end
  return n
end

local function CooldownFooter(list, count)
  local chars, ready = {}, 0
  local nchars = 0
  for _, e in ipairs(list) do
    if not chars[e.char] then chars[e.char] = true; nchars = nchars + 1 end
  end
  local shown = Filter(list, "cooldowns")
  for _, e in ipairs(shown) do
    if e.ready and e.left == 0 then ready = ready + 1 end
  end
  local note = string.format("%d cooldown%s on %d character%s  ||  %d ready", count, count == 1 and "" or "s",
    nchars, nchars == 1 and "" or "s", ready)
  local nxt = ns.NextCooldown(shown)
  if nxt then note = note .. string.format("  ||  next: %s, %s in %s", nxt.char, ns.CooldownShortName(nxt), ns.FormatCooldown(nxt.left)) end
  if (ns.cooldownShortHidden or 0) > 0 then
    note = note .. string.format("  ||  %d short one%s hidden", ns.cooldownShortHidden, ns.cooldownShortHidden == 1 and "" or "s")
  end
  return note
end

-- Keeps the Ready column counting down while the Cooldowns tab is open.
local function UpdateCooldownTicker()
  local want = window:IsShown() and currentView == "cooldowns"
  if want and not cdTicker and C_Timer and type(C_Timer.NewTicker) == "function" then
    cdTicker = C_Timer.NewTicker(30, function()
      if window:IsShown() and currentView == "cooldowns" then
        ns.RefreshWindow()
      elseif cdTicker then
        cdTicker:Cancel(); cdTicker = nil
      end
    end)
  elseif not want and cdTicker then
    cdTicker:Cancel(); cdTicker = nil
  end
end

function ns.RefreshCooldownView()
  if window and window:IsShown() and currentView == "cooldowns" then ns.RefreshWindow() end
end

function ns.RefreshWindow()
  if not window or not window:IsShown() then return end
  local settings = currentView == "settings"
  for name, pane in pairs(panes) do SetPaneShown(pane, currentView == name) end
  for name, b in pairs(tabs) do SetTabSelected(b, name == currentView) end
  window.viewTitle:SetText(settings and "Settings" or VIEWS[currentView].title)
  window.tableBg:SetShown(not settings)
  detail:SetShown(not settings and currentView ~= "cooldowns")
  cdDetail:SetShown(currentView == "cooldowns")
  if window.settingsView then window.settingsView:SetShown(settings) end
  UpdateCooldownTicker()

  footer:ClearAllPoints()
  if currentView == "recipes" then
    scanButton:Show()
    lockedCheck:Show(); lockedCheck.label:Show()
    lockedCheck:SetChecked(ns.db.filters.showLocked and true or false)
    if ns.ahOpen and not ns.recipeScan then scanButton:Enable() else scanButton:Disable() end
    footer:SetPoint("LEFT", lockedCheck.label, "RIGHT", 14, 0)
    footer:SetWidth(WIDTH - 470)
  elseif settings and window.settingsView then
    scanButton:Hide()
    lockedCheck:Hide(); lockedCheck.label:Hide()
    footer:SetPoint("LEFT", window.settingsView.clearButton, "RIGHT", 14, 0)
    footer:SetWidth(WIDTH - 600)
  else
    scanButton:Hide()
    lockedCheck:Hide(); lockedCheck.label:Hide()
    footer:SetPoint("BOTTOMLEFT", 22, 20)
    footer:SetWidth(WIDTH - 300)
  end

  UpdateToolbar()
  local plan = ns.BuildPlan()
  -- The plaques match what the Gold Plan shows, so they skip what the limits hide.
  local limitedPlan = {}
  for _, e in ipairs(plan) do
    if ns.PassesLimits(e, "plan") then limitedPlan[#limitedPlan + 1] = e end
  end
  FillPlaques(limitedPlan)

  if settings then
    if window.settingsView then
      window.settingsView:Load()
      footer:SetText(window.settingsView.footerText or "")
    end
    return
  end

  local full
  if currentView == "plan" then full = plan
  elseif currentView == "recipes" then full = ns.BuildOpportunities()
  elseif currentView == "hidden" then full = ns.BuildHiddenList()
  elseif currentView == "cooldowns" then full = ns.BuildCooldownList()
  elseif currentView == "deals" then
    full = ns.BuildDeals()
    window.dealsEarly = false
    for _, e in ipairs(full) do if e.early then window.dealsEarly = true break end end
  elseif currentView == "suffixes" then
    local pending
    full, pending = ns.BuildSuffixes()
    window.suffixPending = pending
    -- Names of suffixed items load from the game a moment later; look again once.
    if pending > 0 and not window.suffixRetry then
      window.suffixRetry = true
      C_Timer.After(2, function()
        window.suffixRetry = nil
        if currentView == "suffixes" then ns.RefreshWindow() end
      end)
    end
  else full = ns.BuildList() end
  local count, total, chosen, limited = FillPane(panes[currentView], full)
  if currentView == "cooldowns" then
    FillCooldownDetail(chosen, full)
    footer:SetText(count == 0 and total == 0 and "No cooldowns found yet. Open each profession once on each character."
      or CooldownFooter(full, count))
    return
  end
  FillDetail(chosen, currentView)

  local linked = ns.HasAuctionator() and "Auctionator linked" or "|cffff6060Auctionator isn't loaded, so there are no prices|r"
  local note
  local helper = ns.MarketData() and ("helper data " .. ns.TimeAgo(GoldsmithMarket.t)) or nil
  if MARKET_VIEWS[currentView] and not helper then
    note = ns.MarketInstalled() and "Helper data is turned off in Settings." or "Needs the optional Goldsmith Helper. See the README."
  elseif currentView == "deals" then
    note = string.format("%d deals  ||  %s  ||  under by %s or more", count, helper, Pct(ns.db.settings.dealDrop or 0.25))
    if window.dealsEarly then note = note .. "  ||  history still building, so most compare with today's listings" end
  elseif currentView == "suffixes" then
    note = string.format("%d suffixes  ||  %s", count, helper)
      .. ((ns.suffixFew or 0) > 0 and string.format("  ||  %d on fewer than %d items not shown", ns.suffixFew, ns.SUFFIX_MIN_ITEMS) or "")
      .. ((window.suffixPending or 0) > 0 and string.format("  ||  %d names loading", window.suffixPending) or "")
    local d = ns.suffixDiag
    if total == 0 and d and d.named > 0 and d.withSuffix == 0 then
      note = note .. "  ||  the game gave no suffix names yet, type /gs check"
    end
  elseif currentView == "hidden" then
    note = total == 0 and "Nothing hidden yet." or string.format(
      "%d hidden. Right-click one, or select it and press Unhide, to bring it back.", total)
  elseif currentView == "recipes" and not ns.db.recipeListingsTime then
    note = "Press Scan at an auction house to list recipes for sale."
  elseif currentView == "recipes" then
    note = string.format("%d recipes, listed %s", count, ns.TimeAgo(ns.db.recipeListingsTime))
  elseif count + limited < total then
    note = string.format("%d of %d shown, filters on", count, total)
  elseif count == 0 and limited > 0 then
    note = "Everything here is under your limits in Settings."
  elseif count == 0 and currentView == "plan" then
    note = "No profitable crafts yet. Open each profession on each character, then scan the AH."
  elseif count == 0 then
    note = "No recipes saved for this character. Open each profession window once."
  elseif currentView == "plan" then
    note = string.format("%d crafts tracked  ||  %d characters  ||  %s", count, CountCharacters(), linked)
  else
    note = string.format("%d recipes  ||  %d day median  ||  %s", count, ns.db.settings.historyDays, linked)
  end
  if not ns.HasAuctionator() and not MARKET_VIEWS[currentView] then note = linked end
  if (limited or 0) > 0 and (count > 0 or currentView == "recipes") then
    note = note .. string.format("  ||  %d under your limits", limited)
  end
  footer:SetText(note)
end

function ns.ShowWindow(view)
  if not window then CreateWindow() end
  if view then currentView = view end
  window:Show()
  ns.RefreshWindow()
end

function ns.ToggleWindow()
  if window and window:IsShown() then
    window:Hide()
  else
    ns.ShowWindow()
  end
end
