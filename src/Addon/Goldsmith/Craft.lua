-- Goldsmith: craft or buy. Prices each reagent at the cheaper of buying it
-- on the AH (or from a vendor) and crafting it from one of your own recipes.
local addonName, ns = ...

local MAX_DEPTH = 2 -- reagents of reagents, but no deeper

local index -- outputItemID -> list of { recipe, char }
local cache -- itemID -> priced reagent, rebuilt with the index

function ns.BuildCraftIndex()
  index, cache = {}, {}
  for _, c in pairs(ns.db.characters) do
    for _, p in pairs(c.professions or {}) do
      for recipeID, r in pairs(p.recipes or {}) do
        if r.learned and r.output then
          index[r.output] = index[r.output] or {}
          table.insert(index[r.output], { recipe = r, recipeID = recipeID, char = c })
        end
      end
    end
  end
end

local function VendorPrice(itemID)
  local A = Auctionator and Auctionator.API and Auctionator.API.v1
  if not A or type(A.GetVendorPriceByItemID) ~= "function" then return nil end
  local ok, p = pcall(A.GetVendorPriceByItemID, "Goldsmith", itemID)
  if ok and type(p) == "number" and p > 0 then return p end
  return nil
end

-- Returns a table: price (copper or nil), scans (count behind the price),
-- source ("ah", "vendor" or "craft"), craftBy (character table when crafted).
function ns.ReagentPrice(itemID, depth, visiting)
  depth = depth or 0
  if not index then ns.BuildCraftIndex() end
  if depth == 0 and cache[itemID] then return cache[itemID] end

  local result
  local ah, n = ns.WorkingPrice(itemID)
  if ah then
    result = { price = ah, scans = n, source = "ah" }
  else
    local v = VendorPrice(itemID)
    if v then result = { price = v, scans = ns.db.settings.minScans, source = "vendor" } end
  end

  local crafts = index[itemID]
  if crafts and depth < MAX_DEPTH then
    visiting = visiting or {}
    if not visiting[itemID] then
      visiting[itemID] = true
      for _, entry in ipairs(crafts) do
        local r = entry.recipe
        local cost, known, minScans = 0, true, nil
        for _, rg in ipairs(r.reagents or {}) do
          local sub = ns.ReagentPrice(rg.itemID, depth + 1, visiting)
          if sub.price then
            cost = cost + sub.price * rg.qty
            minScans = math.min(minScans or sub.scans, sub.scans)
          else
            known = false
          end
        end
        if known and #(r.reagents or {}) > 0 then
          local qty = ((r.outMin or 1) + (r.outMax or r.outMin or 1)) / 2
          local each = cost / qty
          if not result or each < result.price then
            result = { price = each, scans = minScans or 0, source = "craft", craftBy = entry.char,
              recipe = r, recipeID = entry.recipeID }
          end
        end
      end
      visiting[itemID] = nil
    end
  end

  result = result or { price = nil, scans = 0 }
  if depth == 0 then cache[itemID] = result end
  return result
end

-- Profit for one recipe, with craft or buy reagent prices.
-- Returns cost, price, profit, flags, and per reagent pricing.
function ns.PriceRecipe(r)
  local minScans = ns.db.settings.minScans
  local result = { flags = {}, reagentPrices = {} }
  local newPrice, missing = false, false
  local cost = 0
  for i, rg in ipairs(r.reagents or {}) do
    local rp = ns.ReagentPrice(rg.itemID)
    result.reagentPrices[i] = rp
    if rp.price then
      cost = cost + rp.price * rg.qty
      if rp.scans < minScans then newPrice = true end
    else
      missing = true
    end
  end
  result.cost = (not missing) and cost or nil
  if r.output then
    local p, n = ns.WorkingPrice(r.output)
    if p then
      local qty = ((r.outMin or 1) + (r.outMax or r.outMin or 1)) / 2
      result.price = p * qty
      if n < minScans then newPrice = true end
    else
      missing = true
    end
  else
    result.flags[#result.flags + 1] = "no item"
  end
  if result.cost and result.price then
    result.profit = result.price * ns.AH_CUT - result.cost
  end
  if missing then result.flags[#result.flags + 1] = "no price" end
  if newPrice then result.flags[#result.flags + 1] = "new" end
  return result
end

-- Seconds one craft takes. Profession recipes are spells, so the recipe ID
-- gives the cast time. Saved on the recipe once found. Second value is true
-- when the game didn't say and the setting castDefault was used instead.
function ns.CastSeconds(recipeID, r)
  if r and r.cast then return r.cast, false end
  local ms
  if recipeID and C_Spell and type(C_Spell.GetSpellInfo) == "function" then
    local ok, info = pcall(C_Spell.GetSpellInfo, recipeID)
    if ok and type(info) == "table" then ms = info.castTime end
  elseif recipeID and type(GetSpellInfo) == "function" then
    local ok, _, _, _, castTime = pcall(GetSpellInfo, recipeID)
    if ok then ms = castTime end
  end
  if type(ms) == "number" and ms > 0 then
    if r then r.cast = ms / 1000 end
    return ms / 1000, false
  end
  return ns.db.settings.castDefault, true
end

local function AvgOut(r)
  return ((r.outMin or 1) + (r.outMax or r.outMin or 1)) / 2
end

-- Seconds of casting to make `crafts` of a recipe, plus any reagents you'd
-- craft yourself for it (two levels down, like the pricing).
function ns.CraftSeconds(recipeID, r, crafts, depth)
  depth = depth or 0
  local cast, guessed = ns.CastSeconds(recipeID, r)
  local total = crafts * cast
  if depth < 2 then
    for _, rg in ipairs(r.reagents or {}) do
      local rp = ns.ReagentPrice(rg.itemID, depth > 0 and depth or nil)
      if rp.source == "craft" and rp.recipe then
        local sub = math.ceil(rg.qty * crafts / AvgOut(rp.recipe))
        local s, g = ns.CraftSeconds(rp.recipeID, rp.recipe, sub, depth + 1)
        total = total + s
        guessed = guessed or g
      end
    end
  end
  return total, guessed
end
ns.AvgOut = AvgOut
