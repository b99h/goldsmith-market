-- Goldsmith: settings window (/gs settings, or the Settings button).
local addonName, ns = ...

-- scale turns what you type into what's saved, e.g. 30 (%) -> 0.3.
local FIELDS = {
  { key = "dailyCap",         label = "Crafts per day to plan for" },
  { key = "assistantAuto",    label = "Open the crafting assistant by itself (1 on, 0 off)" },
  { key = "useSalesRate",     label = "Use your real sales for crafts per day (1 on, 0 off)" },
  { key = "castDefault",      label = "Seconds per craft when the game doesn't say" },
  { key = "effortBase",       label = "Minutes to start any craft session" },
  { key = "effortPerReagent", label = "Minutes per reagent to buy or craft first" },
  { key = "effortSwap",       label = "Minutes to mail mats between characters" },
  { key = "historyDays",      label = "Days of price history to keep" },
  { key = "minScans",         label = "Scans before a price is trusted" },
  { key = "floodedDrop",      label = "Flooded when price drops this far under normal (%)", scale = 100 },
  { key = "stalePriceDays",   label = "Price counts as old after (days)" },
  { key = "staleRecipeDays",  label = "Remind to reopen a profession after (days)" },
  { key = "useMarket",        label = "Use Goldsmith Helper data if installed (1 on, 0 off)" },
  { key = "marketShare",      label = "Share of the AH's daily sales you expect (%)", scale = 100 },
  { key = "dealDrop",         label = "Deal when a reagent is this far under usual (%)", scale = 100 },
}

local frame
local boxes = {}

local function Load()
  local S = ns.db.settings
  for _, f in ipairs(FIELDS) do
    local v = S[f.key] or ns.defaults[f.key]
    if f.scale then v = v * f.scale end
    boxes[f.key]:SetText(tostring(math.floor(v * 100 + 0.5) / 100))
  end
end

local function Save()
  local S = ns.db.settings
  local bad = {}
  for _, f in ipairs(FIELDS) do
    local n = tonumber(boxes[f.key]:GetText())
    if n and n >= 0 then
      if f.scale then n = n / f.scale end
      S[f.key] = n
    else
      bad[#bad + 1] = f.label
    end
  end
  if #bad > 0 then
    ns.Print("not saved, these need a number: " .. table.concat(bad, "; "))
  else
    ns.Print("settings saved")
  end
  Load()
  if ns.RefreshWindow then ns.RefreshWindow() end
end

local function Create()
  frame = CreateFrame("Frame", "GoldsmithSettingsFrame", UIParent, "BasicFrameTemplateWithInset")
  if type(frame.CloseButton) == "table" then frame.CloseButton:SetScript("OnClick", function() frame:Hide() end) end
  frame:SetSize(440, 70 + #FIELDS * 28 + 40)
  frame:SetPoint("CENTER", 0, 40)
  frame:SetMovable(true)
  frame:EnableMouse(true)
  frame:RegisterForDrag("LeftButton")
  frame:SetScript("OnDragStart", frame.StartMoving)
  frame:SetScript("OnDragStop", frame.StopMovingOrSizing)
  frame:SetFrameStrata("DIALOG")
  table.insert(UISpecialFrames, "GoldsmithSettingsFrame")

  local title = frame:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
  title:SetPoint("TOP", 0, -5)
  title:SetText("Goldsmith settings")

  for i, f in ipairs(FIELDS) do
    local y = -36 - (i - 1) * 28
    local label = frame:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
    label:SetPoint("TOPLEFT", 18, y - 4)
    label:SetWidth(320)
    label:SetJustifyH("LEFT")
    label:SetText(f.label)
    local box = CreateFrame("EditBox", nil, frame, "InputBoxTemplate")
    box:SetSize(60, 20)
    box:SetPoint("TOPRIGHT", -22, y)
    box:SetAutoFocus(false)
    box:SetScript("OnEnterPressed", function(self) self:ClearFocus(); Save() end)
    box:SetScript("OnEscapePressed", function(self) self:ClearFocus(); Load() end)
    boxes[f.key] = box
  end

  local save = CreateFrame("Button", nil, frame, "UIPanelButtonTemplate")
  save:SetSize(90, 22)
  save:SetPoint("BOTTOMRIGHT", -14, 12)
  save:SetText("Save")
  save:SetScript("OnClick", Save)

  local reset = CreateFrame("Button", nil, frame, "UIPanelButtonTemplate")
  reset:SetSize(90, 22)
  reset:SetPoint("RIGHT", save, "LEFT", -6, 0)
  reset:SetText("Defaults")
  reset:SetScript("OnClick", function()
    for k, v in pairs(ns.defaults) do ns.db.settings[k] = v end
    ns.Print("settings back to defaults")
    Load()
    if ns.RefreshWindow then ns.RefreshWindow() end
  end)

  local clear = CreateFrame("Button", nil, frame, "UIPanelButtonTemplate")
  clear:SetSize(110, 22)
  clear:SetPoint("BOTTOMLEFT", 14, 12)
  clear:SetText("Clear filters")
  clear:SetScript("OnClick", function()
    ns.db.filters = { search = "" }
    ns.Print("filters cleared")
    if ns.ClearSearchBox then ns.ClearSearchBox() end
    if ns.RefreshWindow then ns.RefreshWindow() end
  end)
end

function ns.ShowSettings()
  if not frame then Create() end
  Load()
  frame:Show()
end
