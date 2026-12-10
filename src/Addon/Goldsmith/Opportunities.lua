-- Goldsmith: recipes for sale on the AH that your characters could learn,
-- and Auctionator shopping lists.
local addonName, ns = ...

local CALLER = "Goldsmith"
local RECIPE_CLASS = (Enum and Enum.ItemClass and Enum.ItemClass.Recipe) or 9
local MAX_PAGES = 20

ns.ahOpen = false
ns.On("AUCTION_HOUSE_SHOW", function() ns.ahOpen = true; if ns.RefreshWindow then ns.RefreshWindow() end end)
ns.On("AUCTION_HOUSE_CLOSED", function() ns.ahOpen = false; ns.recipeScan = nil; if ns.RefreshWindow then ns.RefreshWindow() end end)

-- "Schematic: Fire Goggles" -> "fire goggles"
local function TaughtName(itemName)
  if not itemName then return nil end
  local rest = itemName:match("^[^:]+:%s*(.+)$")
  return (rest or itemName):lower()
end

-- Reads "Requires Engineering (225)" from the recipe item's tooltip.
local function RequiredSkill(itemID)
  if not (C_TooltipInfo and type(C_TooltipInfo.GetItemByID) == "function") then return nil end
  local ok, data = pcall(C_TooltipInfo.GetItemByID, itemID)
  if not ok or type(data) ~= "table" then return nil end
  for _, line in ipairs(data.lines or {}) do
    local text = line.leftText
    if type(text) == "string" then
      local prof, skill = text:match("^Requires ([%a%s]+) %((%d+)%)$")
      if prof and skill then return prof, tonumber(skill) end
    end
  end
  return nil
end

local function ResolveNames()
  for itemID, l in pairs(ns.db.recipeListings) do
    if not l.name and C_Item and type(C_Item.GetItemNameByID) == "function" then
      local ok, name = pcall(C_Item.GetItemNameByID, itemID)
      if ok and name then l.name = name end
    end
    if l.name and not l.reqSkill then
      l.reqProf, l.reqSkill = RequiredSkill(itemID)
    end
  end
end

local function FinishScan()
  local scan = ns.recipeScan
  ns.recipeScan = nil
  if not scan then return end
  local ok, results = pcall(C_AuctionHouse.GetBrowseResults)
  if not ok or type(results) ~= "table" then
    ns.Print("couldn't read the recipe search results")
    return
  end
  local now, count = time(), 0
  local listings = {}
  for _, r in ipairs(results) do
    local id = r.itemKey and r.itemKey.itemID
    if id and r.minPrice and r.minPrice > 0 then
      local old = ns.db.recipeListings[id]
      listings[id] = { p = r.minPrice, q = r.totalQuantity, t = now,
        name = old and old.name, reqProf = old and old.reqProf, reqSkill = old and old.reqSkill }
      count = count + 1
      -- Ask the game to load the item so its name and tooltip are ready.
      if C_Item and type(C_Item.RequestLoadItemDataByID) == "function" then
        pcall(C_Item.RequestLoadItemDataByID, id)
      end
    end
  end
  ns.db.recipeListings = listings
  ns.db.recipeListingsTime = now
  ns.Print(string.format("found %d recipes for sale", count))
  -- Names arrive a moment later; resolve them, then again to catch stragglers.
  C_Timer.After(1, function() ResolveNames(); if ns.RefreshWindow then ns.RefreshWindow() end end)
  C_Timer.After(5, function() ResolveNames(); if ns.RefreshWindow then ns.RefreshWindow() end end)
end

local function OnBrowseResults()
  local scan = ns.recipeScan
  if not scan then return end
  local ok, full = pcall(C_AuctionHouse.HasFullBrowseResults)
  if (ok and full) or scan.pages >= MAX_PAGES then
    FinishScan()
    return
  end
  scan.pages = scan.pages + 1
  -- One request at a time, and only when the AH says it's ready.
  C_Timer.After(0.5, function()
    if ns.recipeScan == scan then pcall(C_AuctionHouse.RequestMoreBrowseResults) end
  end)
end
ns.On("AUCTION_HOUSE_BROWSE_RESULTS_UPDATED", OnBrowseResults)
ns.On("AUCTION_HOUSE_BROWSE_RESULTS_ADDED", OnBrowseResults)

-- Runs one AH search for the Recipe category. Started by you, at an open AH.
function ns.ScanRecipes()
  if not ns.ahOpen or not C_AuctionHouse then
    ns.Print("open an auction house first")
    return
  end
  if ns.recipeScan then
    ns.Print("recipe search already running")
    return
  end
  if type(C_AuctionHouse.IsThrottledMessageSystemReady) == "function" then
    local ok, ready = pcall(C_AuctionHouse.IsThrottledMessageSystemReady)
    if ok and not ready then
      ns.Print("the auction house is busy, try again in a few seconds")
      return
    end
  end
  ns.recipeScan = { pages = 0 }
  local ok, err = pcall(C_AuctionHouse.SendBrowseQuery, {
    searchString = "",
    sorts = {},
    filters = {},
    itemClassFilters = { { classID = RECIPE_CLASS } },
  })
  if not ok then
    ns.recipeScan = nil
    ns.Print("recipe search failed: " .. tostring(err))
  else
    ns.Print("searching the auction house for recipes")
  end
end

-- Recipes for sale that a character has in its profession list but hasn't
-- learned, and that would turn a profit. Sorted by fastest payback.
function ns.BuildOpportunities()
  local showLocked = ns.db.filters and ns.db.filters.showLocked
  ns.BuildCraftIndex()
  ResolveNames()
  local byName = {}
  for itemID, l in pairs(ns.db.recipeListings) do
    local key = TaughtName(l.name)
    if key then
      -- Keep the cheapest listing per name.
      if not byName[key] or l.p < byName[key].p then
        byName[key] = { itemID = itemID, p = l.p, q = l.q, t = l.t, reqProf = l.reqProf, reqSkill = l.reqSkill }
      end
    end
  end

  local best = {}
  for _, c in pairs(ns.db.characters) do
    for profName, p in pairs(c.professions or {}) do
      for recipeID, r in pairs(p.recipes or {}) do
        local listing = (not r.learned) and r.name and not ns.IsHidden(recipeID) and byName[r.name:lower()]
        -- Only recipes this character can learn right now, unless the
        -- "Show locked" box is ticked. When the skill needed couldn't be
        -- read, the recipe stays in, marked "skill ?".
        local canLearn = listing and (not listing.reqSkill or (p.skillLevel or 0) >= listing.reqSkill)
        if listing and (canLearn or showLocked) then
          local priced = ns.PriceRecipe(r)
          if priced.profit and priced.profit > 0 then
            local flags = {}
            if not listing.reqSkill then flags[#flags + 1] = "skill ?" end
            if not canLearn then flags[#flags + 1] = "needs " .. listing.reqSkill end
            for _, f in ipairs(priced.flags) do flags[#flags + 1] = f end
            local cd = ns.AssumedCooldown(r.name)
            if cd then flags[#flags + 1] = "cd " .. ns.FormatCooldown(cd) end
            local entry = {
              recipeID = recipeID, name = r.name, char = c.name or "?", charTable = c, recipe = r,
              profession = profName,
              listingItem = listing.itemID, recipePrice = listing.p,
              profit = priced.profit, payback = math.ceil(listing.p / priced.profit),
              canLearn = canLearn, flags = flags, cooldown = cd,
            }
            local prev = best[recipeID]
            -- Prefer a character that can learn it now, then the bigger profit.
            if not prev or (entry.canLearn and not prev.canLearn)
              or (entry.canLearn == prev.canLearn and entry.profit > prev.profit) then
              best[recipeID] = entry
            end
          end
        end
      end
    end
  end

  local list = {}
  for _, e in pairs(best) do list[#list + 1] = e end
  table.sort(list, function(a, b)
    if a.canLearn ~= b.canLearn then return a.canLearn end
    if a.payback ~= b.payback then return a.payback < b.payback end
    if a.profit ~= b.profit then return a.profit > b.profit end
    return a.name < b.name
  end)
  return list
end

local function ItemName(itemID)
  if C_Item and type(C_Item.GetItemNameByID) == "function" then
    local ok, name = pcall(C_Item.GetItemNameByID, itemID)
    if ok and name then return name end
  end
  return nil
end
ns.ItemNameOrNil = ItemName

-- Creates or replaces the Auctionator shopping list "Goldsmith".
-- items: list of { itemID, qty }.
function ns.MakeShoppingList(items, label)
  local A = Auctionator and Auctionator.API and Auctionator.API.v1
  if not A or type(A.CreateShoppingList) ~= "function" then
    ns.Print("this Auctionator version can't take shopping lists. You need:")
    for _, it in ipairs(items) do
      print("    " .. (it.qty and (it.qty .. " x ") or "") .. (ItemName(it.itemID) or ("item " .. it.itemID)))
    end
    return
  end
  local terms, missing = {}, 0
  for _, it in ipairs(items) do
    local name = ItemName(it.itemID)
    if name then
      local term
      if type(A.ConvertToSearchString) == "function" then
        local ok, s = pcall(A.ConvertToSearchString, CALLER, { searchString = name, isExact = true, quantity = it.qty })
        if ok and type(s) == "string" then term = s end
      end
      terms[#terms + 1] = term or ('"' .. name .. '"')
    else
      missing = missing + 1
    end
  end
  if #terms == 0 then
    ns.Print("item names haven't loaded yet, try again in a moment")
    return
  end
  local ok, err = pcall(A.CreateShoppingList, CALLER, "Goldsmith", terms)
  if ok then
    ns.Print(string.format("shopping list \"Goldsmith\" ready in Auctionator's Shopping tab (%s, %d items)",
      label or "crafts", #terms))
    if missing > 0 then ns.Print(missing .. " items skipped because their names haven't loaded yet") end
  else
    ns.Print("couldn't make the shopping list: " .. tostring(err))
  end
end

-- Adds what has to be bought to make qty of itemID. Reagents you craft
-- yourself are opened up into their own reagents, two levels deep.
local function AddNeeds(needs, itemID, qty, depth)
  local rp = ns.ReagentPrice(itemID, depth > 0 and depth or nil)
  if rp.source == "craft" and rp.recipe and depth < 2 then
    local r = rp.recipe
    local made = ((r.outMin or 1) + (r.outMax or r.outMin or 1)) / 2
    local crafts = math.ceil(qty / made)
    for _, rg in ipairs(r.reagents or {}) do
      AddNeeds(needs, rg.itemID, rg.qty * crafts, depth + 1)
    end
  else
    needs[itemID] = (needs[itemID] or 0) + qty
  end
end

-- Shopping list for a Gold Plan entry: everything to buy for the planned crafts,
-- including the mats for reagents you craft yourself, minus what you hold.
function ns.ShopForPlan(entry, count)
  count = count or entry.units
  if ns.StartCraftJob then
    ns.StartCraftJob({ kind = "plan", recipeID = entry.recipeID, name = entry.name, output = entry.output,
      count = count, crafter = entry.crafterTable })
  end
  local reagents = entry.reagents
  if count ~= entry.units and entry.recipe and entry.crafterTable then
    -- What's on hand, on alts or worth crafting can change with the amount.
    local _
    _, reagents = ns.PlanEffort(entry.crafterTable, entry.recipe, count, entry.recipeID)
  end
  local needs = {}
  for _, rg in ipairs(reagents or {}) do
    -- Bought items have what you hold taken off below; for crafted ones, take off
    -- the ones you already made before opening them up.
    if rg.status == "buy" then
      needs[rg.itemID] = (needs[rg.itemID] or 0) + rg.qty * count
    elseif rg.status == "craft" then
      local need = rg.qty * count - (rg.own or 0)
      if need > 0 then AddNeeds(needs, rg.itemID, need, 0) end
    end
  end
  local crafter = entry.crafterTable
  local items = {}
  for itemID, qty in pairs(needs) do
    local have = crafter and ns.Owned(crafter, itemID) or 0
    local need = math.ceil(qty - have)
    if need > 0 then items[#items + 1] = { itemID = itemID, qty = need } end
  end
  table.sort(items, function(a, b) return a.itemID < b.itemID end)
  if #items == 0 then
    ns.Print("nothing to buy for " .. entry.name)
    return
  end
  ns.MakeShoppingList(items, entry.name)
end

-- Shopping list for a recipe to buy: the recipe itself plus reagents for the crafts.
function ns.ShopForOpportunity(entry, count)
  local units = count or ns.db.settings.dailyCap
  if ns.StartCraftJob then
    ns.StartCraftJob({ kind = "recipe", recipeID = entry.recipeID, name = entry.name,
      output = entry.recipe and entry.recipe.output, count = units, crafter = entry.charTable,
      learnItem = entry.listingItem })
  end
  local items = { { itemID = entry.listingItem, qty = 1 } }
  for _, rg in ipairs(entry.recipe.reagents or {}) do
    local own = ns.Owned(entry.charTable, rg.itemID)
    local need = rg.qty * units - own
    if need > 0 then items[#items + 1] = { itemID = rg.itemID, qty = need } end
  end
  ns.MakeShoppingList(items, entry.name)
end

-- Asks how many crafts to shop for, then calls fn(count). Our own small
-- window rather than the game's StaticPopup: touching the game's popup table
-- can spread taint into Blizzard's own dialogs and get the addon blocked.
local qty

local function QtyAccept()
  local n = tonumber(qty.edit:GetText() or "")
  local fn = qty.fn
  qty:Hide()
  if n and n >= 1 and fn then fn(math.floor(n)) end
end

local function CreateQty()
  local BACKDROP = BackdropTemplateMixin and "BackdropTemplate" or nil
  qty = CreateFrame("Frame", "GoldsmithQuantityFrame", UIParent, BACKDROP)
  qty:SetSize(300, 116)
  qty:SetPoint("CENTER", 0, 120)
  qty:SetFrameStrata("DIALOG")
  qty:EnableMouse(true)
  if qty.SetBackdrop then
    qty:SetBackdrop({
      bgFile = "Interface\\DialogFrame\\UI-DialogBox-Background-Dark",
      edgeFile = "Interface\\DialogFrame\\UI-DialogBox-Gold-Border",
      tile = true, tileSize = 32, edgeSize = 32,
      insets = { left = 11, right = 12, top = 12, bottom = 11 },
    })
  end
  table.insert(UISpecialFrames, "GoldsmithQuantityFrame") -- Escape closes it
  qty.text = qty:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
  qty.text:SetPoint("TOP", 0, -20)
  qty.text:SetWidth(260)
  qty.edit = CreateFrame("EditBox", nil, qty, "InputBoxTemplate")
  qty.edit:SetSize(70, 22)
  qty.edit:SetPoint("TOP", qty.text, "BOTTOM", 0, -8)
  qty.edit:SetAutoFocus(false)
  qty.edit:SetNumeric(true)
  qty.edit:SetMaxLetters(4)
  qty.edit:SetJustifyH("CENTER")
  qty.edit:SetScript("OnEnterPressed", QtyAccept)
  qty.edit:SetScript("OnEscapePressed", function() qty:Hide() end)
  qty.ok = CreateFrame("Button", nil, qty, "UIPanelButtonTemplate")
  qty.ok:SetSize(110, 22)
  qty.ok:SetPoint("BOTTOMRIGHT", qty, "BOTTOM", -4, 16)
  qty.ok:SetText("Make list")
  qty.ok:SetScript("OnClick", QtyAccept)
  qty.cancel = CreateFrame("Button", nil, qty, "UIPanelButtonTemplate")
  qty.cancel:SetSize(110, 22)
  qty.cancel:SetPoint("BOTTOMLEFT", qty, "BOTTOM", 4, 16)
  qty.cancel:SetText(CANCEL or "Cancel")
  qty.cancel:SetScript("OnClick", function() qty:Hide() end)
  ns.qtyFrame = qty
end

function ns.AskQuantity(name, default, fn)
  if not qty then CreateQty() end
  qty.fn = fn
  qty.text:SetText(string.format("How many %s do you want to craft?", name or "?"))
  qty.edit:SetText(tostring(default or 5))
  qty:Show()
  qty.edit:SetFocus()
  qty.edit:HighlightText()
end
