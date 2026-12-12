-- Goldsmith: remembers how many of each reagent every character holds.
local addonName, ns = ...

-- withBank true: bags plus bank. The game remembers bank contents after you visit it.
local function CountItem(itemID, withBank)
  if withBank == nil then withBank = true end
  if C_Item and type(C_Item.GetItemCount) == "function" then
    local ok, n = pcall(C_Item.GetItemCount, itemID, withBank)
    if ok and type(n) == "number" then return n end
  end
  if type(GetItemCount) == "function" then
    local ok, n = pcall(GetItemCount, itemID, withBank)
    if ok and type(n) == "number" then return n end
  end
  return 0
end
ns.CountItem = CountItem

-- Reagents used by any saved learned recipe, plus items with a cooldown
-- (like the Salt Shaker) so every character's count is known.
local function ReagentItems()
  local items = {}
  for _, itemID in ipairs(ns.CooldownItems and ns.CooldownItems() or {}) do items[itemID] = true end
  for _, c in pairs(ns.db.characters) do
    for _, p in pairs(c.professions or {}) do
      for _, r in pairs(p.recipes or {}) do
        if r.learned then
          for _, rg in ipairs(r.reagents or {}) do items[rg.itemID] = true end
          if r.output then items[r.output] = true end
        end
      end
    end
  end
  return items
end

function ns.UpdateInventory()
  if not ns.db then return end
  local c = ns.GetCharacter()
  if not c then return end
  local inv, bags = {}, {}
  for itemID in pairs(ReagentItems()) do
    local n = CountItem(itemID, true)
    if n > 0 then
      inv[itemID] = n
      bags[itemID] = math.min(n, CountItem(itemID, false))
    end
  end
  c.inventory = inv
  c.bags = bags
  c.inventoryTime = time()
end

-- How many of an item a character holds (from the last time it was logged in).
function ns.Owned(c, itemID)
  return (c.inventory and c.inventory[itemID]) or 0
end

local pending
local function Schedule()
  if pending then pending:Cancel() end
  pending = C_Timer.NewTimer(2, function()
    pending = nil
    ns.UpdateInventory()
  end)
end

ns.On("PLAYER_LOGIN", Schedule)
ns.On("BAG_UPDATE_DELAYED", Schedule)
ns.On("BANKFRAME_CLOSED", Schedule)
ns.On("TRADE_SKILL_LIST_UPDATE", Schedule)
