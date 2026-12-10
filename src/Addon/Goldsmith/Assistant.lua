-- Goldsmith: the crafting assistant.
-- Making a shopping list commits you to a batch of crafts. Once you close the
-- auction house, a small window lists what has to happen: materials to take
-- from the bank or mail over from an alt, what's still to buy, then each craft
-- in order with a button for it. Every button press is one action you make;
-- nothing is bought, mailed, looted or crafted for you.
local addonName, ns = ...

local WIDTH = 460
local ROW_H = 28
local MAX_ROWS = 16

local win, rows = nil, {}
ns.assistantRows = rows

local function DB() return ns.db end

local function Me()
  local guid = UnitGUID("player")
  return guid and ns.db.characters[guid], guid
end

local function GuidOf(c)
  for guid, ch in pairs(ns.db.characters) do
    if ch == c then return guid end
  end
  return nil
end

local function ItemName(itemID)
  return (ns.ItemNameOrNil and ns.ItemNameOrNil(itemID)) or ("item " .. tostring(itemID))
end

local function AvgOut(r)
  return ((r.outMin or 1) + (r.outMax or r.outMin or 1)) / 2
end

-- Which profession on this character holds the recipe.
local function ProfessionOf(c, recipeID)
  for name, p in pairs(c and c.professions or {}) do
    if p.recipes and p.recipes[recipeID] then return name, p end
  end
  return nil
end

-- Bags and bank for a character: live for the one you're on, saved otherwise.
local function Counts(c, itemID)
  local me = Me()
  if c and c == me and ns.CountItem then
    local total = ns.CountItem(itemID, true)
    local bags = math.min(total, ns.CountItem(itemID, false))
    return bags, total - bags
  end
  local total = c and ns.Owned(c, itemID) or 0
  local bags = c and c.bags and c.bags[itemID]
  if bags == nil then bags = total end
  bags = math.min(bags, total)
  return bags, total - bags
end

-- Starting a job ------------------------------------------------------------

-- Called when a shopping list is made. A new list replaces the old job.
function ns.StartCraftJob(job)
  if not job or not job.recipeID or not job.crafter then return end
  local guid = GuidOf(job.crafter)
  if not guid then return end
  ns.db.craftJob = {
    kind = job.kind, recipeID = job.recipeID, name = job.name, output = job.output,
    count = job.count, done = 0, crafterGUID = guid, learnItem = job.learnItem,
    t = time(), pendingOpen = true,
  }
  if (ns.db.settings.assistantAuto or 1) ~= 0 then
    if ns.ahOpen then
      ns.Print("crafting assistant ready. It opens when you close the auction house, or type /gs craft.")
    else
      ns.ShowAssistant()
    end
  end
end

-- Working out the steps --------------------------------------------------------

-- Returns { learn = step or nil, mats = { ... }, crafts = { ... } }, all live.
function ns.BuildCraftSteps(job)
  job = job or ns.db.craftJob
  if not job then return nil end
  ns.BuildCraftIndex()
  local crafter = ns.db.characters[job.crafterGUID]
  if not crafter then return nil end
  local steps = { mats = {}, crafts = {}, crafter = crafter }
  local profName, prof = ProfessionOf(crafter, job.recipeID)
  local recipe = prof and prof.recipes[job.recipeID]
  if not recipe then return steps end

  if job.kind == "recipe" then
    steps.learn = { itemID = job.learnItem, done = recipe.learned and true or false, char = crafter }
  end

  local matIndex, craftIndex, stock = {}, {}, {}
  local function AddMat(c, itemID, qty, crafted)
    if qty <= 0 then return end
    local key = tostring(itemID) .. ":" .. tostring(c)
    local m = matIndex[key]
    if not m then
      m = { itemID = itemID, char = c, need = 0, craft = 0 }
      matIndex[key] = m
      steps.mats[#steps.mats + 1] = m
    end
    m.need = m.need + qty
    m.craft = m.craft + (crafted or 0)
  end
  -- Takes from what a character holds, so two recipes needing the same
  -- reagent don't both count the same stack.
  local function Take(c, itemID, need)
    local key = tostring(itemID) .. ":" .. tostring(c)
    if stock[key] == nil then
      local bags, bank = Counts(c, itemID)
      stock[key] = bags + bank
    end
    local used = math.min(need, stock[key])
    stock[key] = stock[key] - used
    return used
  end
  local function AddCraft(recipeID, r, c, crafts, itemID, depth, isRoot)
    local key = tostring(recipeID) .. ":" .. tostring(c)
    local s = craftIndex[key]
    if not s then
      local pn, p = ProfessionOf(c, recipeID)
      s = { recipeID = recipeID, recipe = r, char = c, crafts = 0, itemID = itemID, depth = depth,
        profession = pn, skillLine = p and p.skillLine, root = isRoot }
      craftIndex[key] = s
      steps.crafts[#steps.crafts + 1] = s
    end
    s.crafts = s.crafts + crafts
  end

  -- Opens up each reagent: crafted ones become craft steps (deepest first),
  -- everything else becomes a material to gather or buy.
  local function Expand(r, c, crafts, depth)
    for _, rg in ipairs(r.reagents or {}) do
      local need = rg.qty * crafts
      local rp = ns.ReagentPrice(rg.itemID, depth > 0 and depth or nil)
      if rp.source == "craft" and rp.recipe and rp.craftBy and depth < 2 then
        local short = need - Take(c, rg.itemID, need)
        if short > 0 then
          local sub = math.ceil(short / AvgOut(rp.recipe))
          Expand(rp.recipe, rp.craftBy, sub, depth + 1)
          AddCraft(rp.recipeID, rp.recipe, rp.craftBy, sub, rg.itemID, depth + 1, false)
          if rp.craftBy ~= c then
            steps.mails = steps.mails or {}
            steps.mails[#steps.mails + 1] = { itemID = rg.itemID, qty = short, from = rp.craftBy, to = c }
          end
        end
        AddMat(c, rg.itemID, need, short > 0 and short or 0)
      else
        AddMat(c, rg.itemID, need)
      end
    end
  end

  local left = math.max(0, (job.count or 0) - (job.done or 0))
  if left > 0 then Expand(recipe, crafter, left, 0) end
  AddCraft(job.recipeID, recipe, crafter, left, recipe.output, 0, true)
  steps.left = left

  -- Where each material comes from: bags, bank, alts, then the AH.
  for _, m in ipairs(steps.mats) do
    local bags, bank = Counts(m.char, m.itemID)
    m.bags, m.bank = bags, bank
    local short = m.need - m.craft - bags
    m.fromBank = math.max(0, math.min(bank, short))
    short = short - m.fromBank
    m.fromAlts = {}
    if short > 0 and m.craft == 0 then
      for _, other in pairs(ns.db.characters) do
        if other ~= m.char and short > 0 then
          local b, k = Counts(other, m.itemID)
          local n = b + k
          if n > 0 then
            local take = math.min(n, short)
            m.fromAlts[#m.fromAlts + 1] = { char = other, qty = take }
            short = short - take
          end
        end
      end
    end
    m.buy = math.max(0, short)
    m.ready = bags >= m.need
  end

  -- How many of each craft are left, from what's on hand right now.
  for _, s in ipairs(steps.crafts) do
    s.remaining = s.crafts
    if s.root then s.remaining = left end
    s.done = s.remaining <= 0
  end
  return steps
end

-- The window ------------------------------------------------------------------

local function NumAvailable(recipeID)
  local T = C_TradeSkillUI
  if not T or type(T.GetRecipeInfo) ~= "function" then return nil end
  local ok, info = pcall(T.GetRecipeInfo, recipeID)
  if ok and type(info) == "table" then return info.numAvailable end
  return nil
end

-- What the bags alone can make. Crafting can't reach the bank on Forever,
-- and the game's own count isn't always there, so this is the cap.
local function BagsCanMake(recipe)
  if not recipe or not recipe.reagents or #recipe.reagents == 0 then return nil end
  local n
  for _, rg in ipairs(recipe.reagents) do
    local have = 0
    if C_Item and type(C_Item.GetItemCount) == "function" then
      local ok, c = pcall(C_Item.GetItemCount, rg.itemID, false)
      if ok and c then have = c end
    end
    local k = math.floor(have / math.max(1, rg.qty or 1))
    n = n and math.min(n, k) or k
  end
  return n
end

local function CanCraft()
  return C_TradeSkillUI and type(C_TradeSkillUI.CraftRecipe) == "function"
end

local function OpenProfession(step)
  local T = C_TradeSkillUI
  if T and type(T.OpenTradeSkill) == "function" and step.skillLine then
    local ok = pcall(T.OpenTradeSkill, step.skillLine)
    if ok then return end
  end
  ns.Print("open " .. tostring(step.profession) .. ", then press the button again.")
end

local function ButtonClick(self)
  local step = self.step
  if not step then return end
  if self.action == "open" then
    OpenProfession(step)
    -- The recipe list loads a moment later; the button turns into Craft then.
    C_Timer.After(0.5, ns.RefreshAssistant)
    C_Timer.After(1.5, ns.RefreshAssistant)
  elseif self.action == "craft" then
    local n = self.count or 1
    local ok, err = pcall(C_TradeSkillUI.CraftRecipe, step.recipeID, n)
    if not ok then ns.Print("couldn't start the craft: " .. tostring(err)) end
  end
end

local function CreateRow(i)
  local row = CreateFrame("Frame", nil, win.list)
  row:SetSize(WIDTH - 40, ROW_H)
  row:SetPoint("TOPLEFT", 0, -(i - 1) * ROW_H)
  row.icon = CreateFrame("Frame", nil, row)
  row.icon:SetSize(22, 22)
  row.icon:SetPoint("LEFT", 2, 0)
  row.icon.tex = row.icon:CreateTexture(nil, "ARTWORK")
  row.icon.tex:SetAllPoints()
  row.icon.tex:SetTexCoord(0.07, 0.93, 0.07, 0.93)
  row.text = row:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  row.text:SetPoint("LEFT", 30, 0)
  row.text:SetWidth(WIDTH - 170)
  row.text:SetJustifyH("LEFT")
  row.text:SetWordWrap(true)
  row.button = CreateFrame("Button", nil, row, "UIPanelButtonTemplate")
  row.button:SetSize(104, 22)
  row.button:SetPoint("RIGHT", -2, 0)
  row.button:SetScript("OnClick", ButtonClick)
  row.heading = row:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
  row.heading:SetPoint("LEFT", 4, -4)
  rows[i] = row
  return row
end

local function Icon(itemID)
  if itemID and C_Item and type(C_Item.GetItemIconByID) == "function" then
    local ok, icon = pcall(C_Item.GetItemIconByID, itemID)
    if ok and icon then return icon end
  end
  return "Interface\\Icons\\INV_Misc_QuestionMark"
end

local CHECK = "|cff40ff40done|r  "

local function MatText(m, me)
  local name = ItemName(m.itemID)
  local who = (m.char ~= me) and (" for " .. (m.char.name or "?")) or ""
  if m.ready then return string.format("%s%d x %s%s, in bags", CHECK, m.need, name, who) end
  local parts = {}
  if m.fromBank > 0 then parts[#parts + 1] = "take " .. m.fromBank .. " from the bank" end
  for _, a in ipairs(m.fromAlts) do
    parts[#parts + 1] = "mail " .. a.qty .. " from " .. (a.char.name or "?")
  end
  if m.buy > 0 then parts[#parts + 1] = "|cffff8040buy " .. m.buy .. "|r" end
  if m.craft > 0 then
    local inBags = math.min(m.bags, m.need)
    if inBags > 0 then table.insert(parts, 1, inBags .. " in bags") end
    parts[#parts + 1] = "|cff60c0ffcraft " .. m.craft .. " below|r"
  end
  return string.format("%d x %s%s: %s", m.need, name, who, table.concat(parts, ", "))
end

-- Fills the window from the current steps.
function ns.RefreshAssistant()
  if not win or not win:IsShown() then return end
  local job = ns.db.craftJob
  local steps = job and ns.BuildCraftSteps(job)
  local me = Me()
  local list = {}
  local function Head(text) list[#list + 1] = { heading = text } end

  if not job or not steps then
    win.title:SetText("Crafting assistant")
    win.summary:SetText("Nothing planned. Right-click a craft in /gs and make a shopping list to start one.")
  else
    local crafter = steps.crafter
    win.title:SetText(string.format("Crafting %d x %s", job.count or 0, job.name or "?"))
    local whereNow = crafter == me and "You're on the right character."
      or ("Crafts happen on " .. (crafter.name or "?") .. ". Gather here, then log over.")
    win.summary:SetText(string.format("%d of %d crafted.  %s", job.done or 0, job.count or 0, whereNow))

    if steps.learn then
      Head("LEARN THE RECIPE")
      list[#list + 1] = { learn = steps.learn }
    end
    Head("GET YOUR MATERIALS")
    for _, m in ipairs(steps.mats) do list[#list + 1] = { mat = m } end
    for _, ml in ipairs(steps.mails or {}) do list[#list + 1] = { mail = ml } end
    Head("CRAFT IN THIS ORDER")
    for _, s in ipairs(steps.crafts) do list[#list + 1] = { craft = s } end
  end

  for i, item in ipairs(list) do
    if i > MAX_ROWS then break end
    local row = rows[i] or CreateRow(i)
    row:Show()
    row.button:Hide()
    row.icon:Hide()
    row.text:SetText("")
    row.heading:SetText("")
    row.step = nil
    if item.heading then
      row.heading:SetText(item.heading)
    elseif item.learn then
      row.icon:Show(); row.icon.tex:SetTexture(Icon(item.learn.itemID))
      row.text:SetText(item.learn.done and (CHECK .. "learned") or
        ("Learn " .. ItemName(item.learn.itemID) .. " on " .. (item.learn.char.name or "?") ..
         ": right-click it in your bags once you've bought it"))
    elseif item.mat then
      row.icon:Show(); row.icon.tex:SetTexture(Icon(item.mat.itemID))
      row.text:SetText(MatText(item.mat, me))
    elseif item.mail then
      local ml = item.mail
      row.icon:Show(); row.icon.tex:SetTexture(Icon(ml.itemID))
      row.text:SetText(string.format("After crafting, %s mails %d x %s to %s",
        ml.from.name or "?", ml.qty, ItemName(ml.itemID), ml.to.name or "?"))
    elseif item.craft then
      local s = item.craft
      row.icon:Show(); row.icon.tex:SetTexture(Icon(s.itemID))
      local who = s.char ~= steps.crafter and (" on " .. (s.char.name or "?")) or ""
      if s.done then
        row.text:SetText(string.format("%s%s%s", CHECK, ItemName(s.itemID), who))
      else
        row.text:SetText(string.format("Craft %d x %s%s  |cff999999(%s)|r", s.remaining,
          ItemName(s.itemID), who, s.profession or "?"))
        row.step = s
        row.button.step = s
        row.button:Show()
        row.button:Enable()
        if s.char ~= me then
          row.button:SetText("On " .. (s.char.name or "?"))
          row.button:Disable()
          row.button.action = nil
        elseif not CanCraft() then
          row.button:SetText("Craft in window")
          row.button:Disable()
          row.button.action = nil
        elseif (ns.OpenProfessionName and ns.OpenProfessionName() or ns.openProf) ~= s.profession then
          row.button:SetText("Open " .. (s.profession or "?"))
          row.button.action = "open"
        else
          local avail = NumAvailable(s.recipeID)
          local own = BagsCanMake(s.recipe)
          if own ~= nil then avail = avail and math.min(avail, own) or own end
          local n = math.min(s.remaining, avail or s.remaining)
          if avail ~= nil and avail <= 0 then
            row.button:SetText("Need mats")
            row.button:Disable()
            row.button.action = nil
          else
            row.button:SetText("Craft " .. n)
            row.button.action = "craft"
            row.button.count = n
          end
        end
      end
    end
  end
  for i = #list + 1, #rows do rows[i]:Hide(); rows[i].step = nil; rows[i].button.step = nil end
  local shown = math.min(#list, MAX_ROWS)
  win:SetHeight(110 + math.max(1, shown) * ROW_H)
  if job and steps and steps.left == 0 then
    win.summary:SetText("|cff40ff40All " .. (job.count or 0) .. " crafted.|r Post them on the AH, then press Finish.")
  end
end

local function CreateAssistant()
  local BACKDROP = BackdropTemplateMixin and "BackdropTemplate" or nil
  win = CreateFrame("Frame", "GoldsmithAssistantFrame", UIParent, BACKDROP)
  win:SetSize(WIDTH, 200)
  win:SetPoint("RIGHT", UIParent, "RIGHT", -80, 60)
  win:SetMovable(true)
  win:SetClampedToScreen(true)
  win:EnableMouse(true)
  win:RegisterForDrag("LeftButton")
  win:SetScript("OnDragStart", win.StartMoving)
  win:SetScript("OnDragStop", win.StopMovingOrSizing)
  win:SetFrameStrata("MEDIUM")
  table.insert(UISpecialFrames, "GoldsmithAssistantFrame")
  if win.SetBackdrop then
    win:SetBackdrop({
      bgFile = "Interface\\DialogFrame\\UI-DialogBox-Background-Dark",
      edgeFile = "Interface\\DialogFrame\\UI-DialogBox-Gold-Border",
      tile = true, tileSize = 32, edgeSize = 32,
      insets = { left = 11, right = 12, top = 12, bottom = 11 },
    })
  end
  win.title = win:CreateFontString(nil, "OVERLAY", "GameFontNormal")
  win.title:SetPoint("TOPLEFT", 20, -18)
  win.title:SetWidth(WIDTH - 70)
  win.title:SetJustifyH("LEFT")
  win.summary = win:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  win.summary:SetPoint("TOPLEFT", 20, -38)
  win.summary:SetWidth(WIDTH - 40)
  win.summary:SetJustifyH("LEFT")

  local close = CreateFrame("Button", nil, win, "UIPanelCloseButton")
  close:SetPoint("TOPRIGHT", -6, -6)
  close:SetScript("OnClick", function() win:Hide() end)

  win.list = CreateFrame("Frame", nil, win)
  win.list:SetPoint("TOPLEFT", 20, -60)
  win.list:SetSize(WIDTH - 40, MAX_ROWS * ROW_H)

  local finish = CreateFrame("Button", nil, win, "UIPanelButtonTemplate")
  finish:SetSize(100, 22)
  finish:SetPoint("BOTTOMRIGHT", -18, 16)
  finish:SetText("Finish")
  finish:SetScript("OnClick", function()
    ns.db.craftJob = nil
    win:Hide()
    ns.Print("crafting job cleared.")
  end)
  finish:SetScript("OnEnter", function(self)
    GameTooltip:SetOwner(self, "ANCHOR_TOP")
    GameTooltip:AddLine("Clear this job")
    GameTooltip:AddLine("Making a new shopping list also replaces it", 1, 1, 1)
    GameTooltip:Show()
  end)
  finish:SetScript("OnLeave", function() GameTooltip:Hide() end)

  local main = CreateFrame("Button", nil, win, "UIPanelButtonTemplate")
  main:SetSize(100, 22)
  main:SetPoint("BOTTOMLEFT", 18, 16)
  main:SetText("Goldsmith")
  main:SetScript("OnClick", function() ns.ShowWindow() end)
  ns.assistantFrame = win
end

function ns.ShowAssistant()
  if not win then CreateAssistant() end
  if ns.db.craftJob then ns.db.craftJob.pendingOpen = false end
  win:Show()
  ns.RefreshAssistant()
end

function ns.ToggleAssistant()
  if win and win:IsShown() then win:Hide() else ns.ShowAssistant() end
end

-- Events -----------------------------------------------------------------------

local function Auto() return ns.db and (ns.db.settings.assistantAuto or 1) ~= 0 end

-- Close the AH with a job waiting: open the assistant.
ns.On("AUCTION_HOUSE_CLOSED", function()
  local job = ns.db and ns.db.craftJob
  if job and job.pendingOpen and Auto() then
    C_Timer.After(0.3, ns.ShowAssistant)
  end
end)

-- Log into a character with a part to play: open it after things settle.
ns.On("PLAYER_LOGIN", function()
  local job = ns.db and ns.db.craftJob
  if not job or not Auto() then return end
  C_Timer.After(6, function()
    local me = Me()
    local steps = ns.BuildCraftSteps(job)
    if not steps or not me then return end
    local part = steps.crafter == me
    for _, s in ipairs(steps.crafts) do if s.char == me and not s.done then part = true end end
    for _, m in ipairs(steps.mats) do
      for _, a in ipairs(m.fromAlts) do if a.char == me then part = true end end
    end
    if part then ns.ShowAssistant() end
  end)
end)

-- Count finished crafts of the main item.
ns.On("UNIT_SPELLCAST_SUCCEEDED", function(unit, _, spellID)
  local job = ns.db and ns.db.craftJob
  if unit ~= "player" or not job or spellID ~= job.recipeID then return end
  if UnitGUID("player") ~= job.crafterGUID then return end
  job.done = math.min(job.count or 0, (job.done or 0) + 1)
  ns.RefreshAssistant()
end)

for _, ev in ipairs({ "BAG_UPDATE_DELAYED", "TRADE_SKILL_SHOW", "TRADE_SKILL_LIST_UPDATE", "BANKFRAME_OPENED",
  "BANKFRAME_CLOSED", "MAIL_INBOX_UPDATE", "NEW_RECIPE_LEARNED" }) do
  ns.On(ev, function()
    if win and win:IsShown() then
      if ev == "NEW_RECIPE_LEARNED" or ev == "BAG_UPDATE_DELAYED" then
        -- Let the inventory and recipe saves catch up first.
        C_Timer.After(2.5, ns.RefreshAssistant)
      else
        ns.RefreshAssistant()
      end
    end
  end)
end
