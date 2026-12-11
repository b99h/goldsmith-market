-- Goldsmith: reads the open profession window and saves its recipes.
local addonName, ns = ...

local T = C_TradeSkillUI

-- True when the window shows someone else's profession (a link or guild view).
local function ViewingOther()
  if not T then return true end
  for _, fn in ipairs({ "IsTradeSkillLinked", "IsTradeSkillGuild", "IsNPCCrafting" }) do
    if type(T[fn]) == "function" then
      local ok, v = pcall(T[fn])
      if ok and v then return true end
    end
  end
  return false
end

local function ProfessionName()
  if type(T.GetBaseProfessionInfo) == "function" then
    local ok, info = pcall(T.GetBaseProfessionInfo)
    if ok and type(info) == "table" and info.professionName and info.professionName ~= "" then
      return info.professionName, info
    end
  end
  if type(T.GetChildProfessionInfo) == "function" then
    local ok, info = pcall(T.GetChildProfessionInfo)
    if ok and type(info) == "table" and info.professionName and info.professionName ~= "" then
      return info.professionName, info
    end
  end
  return nil
end

local function RecipeIDs()
  for _, fn in ipairs({ "GetAllRecipeIDs", "GetFilteredRecipeIDs" }) do
    if type(T[fn]) == "function" then
      local ok, ids = pcall(T[fn])
      if ok and type(ids) == "table" and #ids > 0 then return ids end
    end
  end
  return nil
end

local function ReadReagents(schematic)
  local reagents = {}
  for _, slot in ipairs(schematic.reagentSlotSchematics or {}) do
    -- Keep required slots only; optional and finishing reagents aren't part of the base cost.
    local required = slot.required
    if required == nil then required = true end
    local first = slot.reagents and slot.reagents[1]
    if required and first and first.itemID and (slot.quantityRequired or 0) > 0 then
      reagents[#reagents + 1] = { itemID = first.itemID, qty = slot.quantityRequired }
    end
  end
  return reagents
end

local function ReadRecipe(recipeID)
  local ok, info = pcall(T.GetRecipeInfo, recipeID)
  if not ok or type(info) ~= "table" then return nil end
  if info.isDummyRecipe or info.isGatheringRecipe or info.isRecraft then return nil end
  local r = { name = info.name, learned = info.learned and true or false }
  if type(T.GetRecipeSchematic) == "function" then
    local ok2, s = pcall(T.GetRecipeSchematic, recipeID, false)
    if ok2 and type(s) == "table" then
      r.output = (s.outputItemID and s.outputItemID > 0) and s.outputItemID or nil
      r.outMin = s.quantityMin or 1
      r.outMax = s.quantityMax or r.outMin
      r.reagents = ReadReagents(s)
    end
  end
  return r
end

-- Saves every recipe in the open profession window for this character.
function ns.SyncOpenProfession(verbose)
  if not ns.db or not T then return end
  if ViewingOther() then return end
  local name, info = ProfessionName()
  if not name then
    if verbose then ns.Print("open a profession window first") end
    return
  end
  local ids = RecipeIDs()
  if not ids then
    if verbose then ns.Print("the profession window has no recipes loaded yet") end
    return
  end
  ns.openProf = name
  local c = ns.GetCharacter()
  if not c then return end
  local p = c.professions[name] or {}
  local oldRecipes = p.recipes or {}
  local recipes = {}
  local learned = 0
  for _, id in ipairs(ids) do
    local r = ReadRecipe(id)
    if r then
      if r.learned then ns.ReadCooldown(id, r, oldRecipes[id]) end
      recipes[id] = r
      if r.learned then learned = learned + 1 end
    end
  end
  p.recipes = recipes
  p.lastSynced = time()
  -- After a shared transmute, the game's timers show which ones really share it.
  ns.LearnCooldownGroup(c, recipes)
  if info then
    p.skillLevel = info.skillLevel or p.skillLevel
    p.maxSkillLevel = info.maxSkillLevel or p.maxSkillLevel
  end
  c.professions[name] = p
  if verbose or not ns.syncedThisSession[name] then
    ns.Print(string.format("saved %d learned recipes for %s", learned, name))
  end
  ns.syncedThisSession[name] = true
  if ns.RefreshWindow then ns.RefreshWindow() end
  if ns.RefreshAssistant then ns.RefreshAssistant() end
end

ns.syncedThisSession = {}

-- Which of your professions the window shows right now, or nil when it's
-- closed or showing someone else's.
function ns.OpenProfessionName()
  if not ns.tradeSkillShown or not T or ViewingOther() then return nil end
  local name = ProfessionName()
  return name or ns.openProf
end

-- The recipe list arrives in bursts; wait for it to settle before reading.
local pending
local function Schedule()
  if pending then pending:Cancel() end
  pending = C_Timer.NewTimer(1, function()
    pending = nil
    ns.SyncOpenProfession(false)
  end)
end

ns.On("TRADE_SKILL_SHOW", function()
  ns.tradeSkillShown = true
  Schedule()
end)
ns.On("TRADE_SKILL_LIST_UPDATE", Schedule)
ns.On("NEW_RECIPE_LEARNED", Schedule)
ns.On("TRADE_SKILL_CLOSE", function()
  ns.openProf = nil
  ns.tradeSkillShown = false
  if ns.RefreshAssistant then ns.RefreshAssistant() end
end)

-- Starts the timer the moment you finish a cooldown craft, window or not.
-- Recipes sharing a cooldown (transmutes) all start it together.
ns.On("UNIT_SPELLCAST_SUCCEEDED", function(unit, _, spellID)
  if unit ~= "player" or not ns.db or not spellID then return end
  local c = ns.GetCharacter()
  if not c then return end
  for _, p in pairs(c.professions or {}) do
    local r = p.recipes and p.recipes[spellID]
    if r and r.cdLen then
      local ready = time() + r.cdLen
      local group = ns.CooldownGroup(r)
      if group then c.lastGroupCast = { recipeID = spellID, group = group, t = time() } end
      for _, p2 in pairs(c.professions) do
        for _, r2 in pairs(p2.recipes or {}) do
          if r2 == r or (group and r2.learned and ns.CooldownGroup(r2) == group) then
            r2.cdReady = ready
          end
        end
      end
      if ns.RefreshWindow then ns.RefreshWindow() end
      return
    end
  end
end)
