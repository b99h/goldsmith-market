-- Goldsmith: the Gold Plan, one ranked list of crafts across all characters.
local addonName, ns = ...

-- Effort for one crafter: which reagents must be bought, and whether
-- another character holds reagents this crafter would need mailed over.
local function Effort(crafter, r, units, recipeID)
  local S = ns.db.settings
  local toBuy, crafts, swap = 0, 0, false
  local reagents = {}
  -- Casting time: the crafts themselves, then reagents you craft first.
  local craftSec, guessed = ns.CastSeconds(recipeID, r)
  craftSec = craftSec * units
  for _, rg in ipairs(r.reagents or {}) do
    local need = rg.qty * units
    local own = ns.Owned(crafter, rg.itemID)
    local others = 0
    for _, other in pairs(ns.db.characters) do
      if other ~= crafter then others = others + ns.Owned(other, rg.itemID) end
    end
    local status, craftBy
    if own >= need then
      status = "own"
    elseif own + others >= need then
      status = "alt"
      swap = true
    else
      local rp = ns.ReagentPrice(rg.itemID)
      if rp.source == "craft" and rp.craftBy then
        -- Cheaper to make it yourself: one extra crafting step instead of a purchase.
        status = "craft"
        craftBy = rp.craftBy.name
        crafts = crafts + 1
        if rp.craftBy ~= crafter then swap = true end
        local sub = math.ceil((need - own) / ns.AvgOut(rp.recipe))
        local s, g = ns.CraftSeconds(rp.recipeID, rp.recipe, sub, 1)
        craftSec = craftSec + s
        guessed = guessed or g
      else
        status = "buy"
        toBuy = toBuy + 1
      end
    end
    reagents[#reagents + 1] = { itemID = rg.itemID, qty = rg.qty, own = own, others = others,
      status = status, craftBy = craftBy }
  end
  local minutes = S.effortBase + (toBuy + crafts) * S.effortPerReagent + (swap and S.effortSwap or 0)
    + math.floor(units / 20) * S.effortPer20 + craftSec / 60
  return minutes, reagents, toBuy, craftSec, guessed
end
ns.PlanEffort = Effort

local function OutputFlags(r, flags)
  local S = ns.db.settings
  if not r.output then return end
  local median, n, newest = ns.PriceInfo(r.output)
  if newest and time() - newest > S.stalePriceDays * 86400 then
    flags[#flags + 1] = "old price"
  end
  if median and n >= S.minScans then
    local current = ns.CurrentPrice(r.output)
    if current and current < median * (1 - S.floodedDrop) then
      flags[#flags + 1] = "flooded"
    end
  end
  -- Optional helper: how fast it sells on the whole auction house.
  local demand = ns.MarketDemand and ns.MarketDemand(r.output)
  if demand == "hot" then
    flags[#flags + 1] = "hot seller"
  elseif demand == "slow" then
    flags[#flags + 1] = "slow market"
  end
end

-- Hiding -------------------------------------------------------------------
-- Hidden crafts are keyed by recipe, so hiding one removes it from the Gold
-- Plan, Recipes to buy and This character alike. The Hidden tab lists them.

function ns.IsHidden(recipeID)
  return recipeID ~= nil and ns.db.hidden and ns.db.hidden[recipeID] ~= nil
end

function ns.HideEntry(e, itemID)
  if not e or not e.recipeID then return false end
  ns.db.hidden[e.recipeID] = { name = e.name, output = itemID or e.output or (e.recipe and e.recipe.output),
    profession = e.profession, t = time() }
  ns.Print("hid " .. tostring(e.name) .. ". It's under the Hidden tab if you want it back.")
  return true
end

function ns.UnhideRecipe(recipeID)
  local h = ns.db.hidden[recipeID]
  if not h then return false end
  ns.db.hidden[recipeID] = nil
  ns.Print("brought back " .. tostring(h.name) .. ".")
  return true
end

-- Finds a recipe saved on any character.
function ns.FindRecipe(recipeID)
  for _, c in pairs(ns.db.characters) do
    for _, p in pairs(c.professions or {}) do
      local r = p.recipes and p.recipes[recipeID]
      if r then return r end
    end
  end
  return nil
end

function ns.BuildHiddenList()
  local list = {}
  for recipeID, h in pairs(ns.db.hidden or {}) do
    list[#list + 1] = { recipeID = recipeID, name = h.name or "?", output = h.output,
      profession = h.profession, hiddenAt = h.t, recipe = ns.FindRecipe(recipeID), flags = {} }
  end
  table.sort(list, function(a, b) return a.name < b.name end)
  return list
end

-- Builds the ranked list. Each entry: name, crafter, profit (each), units,
-- minutes, perMin (gold per minute, in copper), flags, reagents, others.
function ns.BuildPlan()
  ns.BuildCraftIndex()
  local S = ns.db.settings
  local groups = {}
  for _, c in pairs(ns.db.characters) do
    for profName, p in pairs(c.professions or {}) do
      local stale = p.lastSynced and (time() - p.lastSynced > S.staleRecipeDays * 86400)
      for recipeID, r in pairs(p.recipes or {}) do
        if r.learned and r.output and not ns.IsHidden(recipeID) then
          local g = groups[recipeID]
          if not g then
            g = { recipe = r, crafters = {}, profession = profName }
            groups[recipeID] = g
          end
          g.crafters[#g.crafters + 1] = { char = c, stale = stale, recipe = r }
        end
      end
    end
  end

  local plan = {}
  for recipeID, g in pairs(groups) do
    local r = g.recipe
    local priced = ns.PriceRecipe(r)
    if priced.profit and priced.profit > 0 then
      -- Units per day: your real sales once there's history, else the setting.
      local units, unitsSource, sales = ns.UnitsPerDay(r.output)
      -- Cooldown crafts: one per character per cooldown, from whoever is ready.
      local pool, cdLen, cdRecipe, ready, nextReady = g.crafters, nil, nil, nil, nil
      for _, cr in ipairs(g.crafters) do
        if cr.recipe.cdLen and (not cdLen or cr.recipe.cdLen > cdLen) then
          cdLen, cdRecipe = cr.recipe.cdLen, cr.recipe
        end
      end
      if cdLen then
        ready = {}
        for _, cr in ipairs(g.crafters) do
          local left = ns.CooldownLeft(cr.recipe)
          if left <= 0 then
            ready[#ready + 1] = cr
          elseif not nextReady or left < nextReady.left then
            nextReady = { name = cr.char.name or "?", left = left }
          end
        end
        units, unitsSource = math.max(1, #ready), "cooldown"
        if #ready > 0 then pool = ready end
      end
      -- Pick the crafter with the least effort.
      local best
      for _, cr in ipairs(pool) do
        local minutes, reagents, toBuy, craftSec, guessed = Effort(cr.char, r, units, recipeID)
        if not best or minutes < best.minutes then
          best = { crafter = cr, minutes = minutes, reagents = reagents, toBuy = toBuy,
            craftSec = craftSec, guessed = guessed }
        end
      end
      local flags = {}
      for _, f in ipairs(priced.flags) do flags[#flags + 1] = f end
      OutputFlags(r, flags)
      if best.crafter.stale then flags[#flags + 1] = "resync" end
      if sales and sales.sellRate and sales.outcomes >= 5 and sales.sellRate < 0.4 then
        flags[#flags + 1] = "slow seller"
      end
      local readyChars
      if cdLen then
        -- Each extra character means logging over to them.
        best.minutes = best.minutes + (units - 1) * S.effortSwap
        readyChars = {}
        for _, cr in ipairs(ready) do readyChars[#readyChars + 1] = cr.char end
        if #ready == 0 then
          flags[#flags + 1] = "cd " .. ns.FormatCooldown(nextReady and nextReady.left or 0)
        else
          flags[#flags + 1] = "cd ready"
        end
      end
      local others = {}
      for _, cr in ipairs(g.crafters) do
        if cr ~= best.crafter then others[#others + 1] = cr.char.name end
      end
      plan[#plan + 1] = {
        recipeID = recipeID,
        recipe = r,
        profession = g.profession,
        craftSec = best.craftSec,
        castGuessed = best.guessed,
        name = r.name or "?",
        output = r.output,
        crafter = best.crafter.char.name or "?",
        crafterTable = best.crafter.char,
        profit = priced.profit,
        cost = priced.cost,
        price = priced.price,
        units = units,
        unitsSource = unitsSource,
        cooldown = cdLen,
        cdSource = cdRecipe and cdRecipe.cdSource,
        cdGroup = cdRecipe and ns.CooldownGroup(cdRecipe),
        readyChars = readyChars,
        nextReady = nextReady,
        waitUnits = readyChars and #readyChars or nil,
        sales = sales,
        minutes = best.minutes,
        perMin = priced.profit * units / best.minutes,
        flags = flags,
        reagents = best.reagents,
        others = others,
      }
    end
  end
  table.sort(plan, function(a, b)
    -- Cooldown crafts nobody can make right now sink below the rest.
    local wa, wb = a.waitUnits ~= 0, b.waitUnits ~= 0
    if wa ~= wb then return wa end
    if a.perMin ~= b.perMin then return a.perMin > b.perMin end
    return a.name < b.name
  end)
  -- Shared cooldowns (transmutes): a character's one transmute goes to the
  -- best paying one; the others show it as taken.
  local claimed = {}
  for _, e in ipairs(plan) do
    if e.cdGroup and e.readyChars then
      claimed[e.cdGroup] = claimed[e.cdGroup] or {}
      local free, taken = {}, nil
      for _, ch in ipairs(e.readyChars) do
        if claimed[e.cdGroup][ch] then
          taken = taken or claimed[e.cdGroup][ch]
        else
          claimed[e.cdGroup][ch] = e.name
          free[#free + 1] = ch
        end
      end
      if free[1] and e.crafterTable and claimed[e.cdGroup][e.crafterTable] ~= e.name then
        e.crafterTable, e.crafter = free[1], free[1].name or "?"
      end
      if taken then
        e.sharedWith = taken
        if #free == 0 then
          for i, f in ipairs(e.flags) do
            if f == "cd ready" then e.flags[i] = "cd shared" end
          end
        end
      end
      e.readyChars = free
      e.waitUnits = #free
    end
  end
  return plan
end
