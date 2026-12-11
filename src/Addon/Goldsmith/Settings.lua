-- Goldsmith: the Settings tab (/gs settings). Changes save as you make them.
local addonName, ns = ...

-- kind: "number" or "check". mult turns what you type into what's saved:
-- gold to copper is 10000, silver to copper 100, a percentage 0.01.
-- min and max are in what you type.
local SECTIONS = {
  { title = "PLANNING", col = 1, fields = {
    { key = "dailyCap", kind = "number", label = "Crafts per day to plan for", width = 50, min = 1, max = 100,
      help = "How many of each craft the plan suggests per day when Goldsmith can't see your real sales. Cooldown crafts always count once per ready character." },
    { key = "useSalesRate", kind = "check", label = "Use my real sales for crafts per day",
      help = "When on, Goldsmith uses how many you actually sold from your AH mail to decide crafts per day." },
  } },
  { title = "HIDE THE SMALL STUFF", col = 1, note = "0 turns a limit off. Each tab's footer counts what a limit hides.", fields = {
    { key = "minProfit", kind = "number", label = "Hide crafts that profit less than", unit = "g", mult = 10000, width = 70, min = 0, max = 100000, money = true,
      help = "Crafts that make less than this each are hidden from the Gold Plan, This character and Recipes to buy. Crafts with no known price stay. Cooldown crafts are never hidden. 0 shows everything." },
    { key = "minPerHour", kind = "number", label = "Hide crafts that make less than, per hour", unit = "g", mult = 10000, width = 70, min = 0, max = 100000, money = true,
      help = "Crafts that make less than this per hour are hidden from the Gold Plan and This character. 0 shows everything." },
    { key = "minMovePrice", kind = "number", label = "Ignore price moves on items that sell under", unit = "g", mult = 10000, width = 70, min = 0, max = 100000, money = true,
      help = "Cheap items swing by big percentages over a few copper, like a 30c move on Melon Juice. Items under this price stay out of the login list of what moved, the Deals tab and Market momentum. 0 shows everything." },
    { key = "minMoveAmount", kind = "number", label = "Ignore price moves smaller than", unit = "s", mult = 100, width = 70, min = 0, max = 10000000, money = true,
      help = "A move has to be at least this much per item to show in the login list or the Deals tab. 0 shows every move." },
  } },
  { title = "COOLDOWNS", col = 1, fields = {
    { key = "cdLoginList", kind = "check", label = "List ready cooldowns when I log in",
      help = "One chat line at login with what's ready on any character." },
    { key = "cdReadyAlert", kind = "check", label = "Tell me in chat when a cooldown comes ready",
      help = "A chat line the moment a cooldown on any character comes ready while you're playing." },
    { key = "cdShowShort", kind = "check", label = "Show short cooldowns (under 12 hours)",
      help = "Adds cooldowns under 12 hours, like Iron to Gold, to the Cooldowns tab. They never send chat alerts." },
    { key = "cdTrackStudy", kind = "check", label = "Track Dedicated Study",
      help = "Adds the Legacy perk Dedicated Study to the Cooldowns tab for each character that has it." },
  } },
  { title = "PRICES", col = 2, fields = {
    { key = "floodedDrop", kind = "number", label = "Flooded when the price falls under normal by", unit = "%", mult = 0.01, width = 50, min = 0, max = 100,
      help = "An item is marked flooded when today's price is this far under its usual price." },
    { key = "stalePriceDays", kind = "number", label = "A price counts as old after", unit = "days", width = 50, min = 1, max = 30,
      help = "Prices older than this are marked old, and the plan trusts them less." },
    { key = "historyDays", kind = "number", label = "Days of price history to keep", unit = "days", width = 50, min = 1, max = 60,
      help = "How far back the charts and usual prices look." },
  } },
  { title = "GOLDSMITH HELPER", col = 2, fields = {
    { key = "useMarket", kind = "check", label = "Use Goldsmith Helper data when it's installed",
      help = "Use the market data from Goldsmith Helper when it's installed. Turn off to use only your own scans." },
    { key = "dealDrop", kind = "number", label = "A reagent is a deal when it's under usual by", unit = "%", mult = 0.01, width = 50, min = 0, max = 100,
      help = "The Deals tab lists reagents listed this far under their usual price." },
    { key = "marketShare", kind = "number", label = "Share of the AH's daily sales you expect", unit = "%", mult = 0.01, width = 50, min = 0, max = 100,
      help = "How much of each item's daily sales you expect to win. Used to size crafts per day." },
  } },
  { title = "CRAFTING ASSISTANT", col = 2, fields = {
    { key = "assistantAuto", kind = "check", label = "Open the assistant by itself after you shop",
      help = "Opens the crafting assistant on its own after you buy what the plan needs." },
  } },
}
ns.SETTINGS_SECTIONS = SECTIONS

local FIELD_COUNT = 0
for _, sec in ipairs(SECTIONS) do FIELD_COUNT = FIELD_COUNT + #sec.fields end

local ABOUT_EMPTY = "Hover any option to see what it does."
local ROW_H = 26

-- What you type, turned into what's saved. Returns nil for bad input.
function ns.SettingFromText(f, text)
  local n = tonumber((text or ""):match("^%s*(.-)%s*$"))
  if not n or n ~= n then return nil end
  if n < (f.min or 0) or (f.max and n > f.max) then return nil end
  local v = n * (f.mult or 1)
  if f.money then v = math.floor(v + 0.5) end
  return v
end

-- What's saved, shown the way you type it: 15000 copper as "1.5" gold.
function ns.SettingToText(f, v)
  if v == nil then v = ns.defaults[f.key] or 0 end
  local n = v / (f.mult or 1)
  n = math.floor(n * 100 + 0.5) / 100
  if n == math.floor(n) then return tostring(math.floor(n)) end
  return tostring(n)
end

local function Changed()
  if ns.RefreshWindow then ns.RefreshWindow() end
end

local function SetBoxBorder(box, r, g, b)
  for _, part in ipairs({ "Left", "Middle", "Right" }) do
    local tex = box[part] or (box.GetName and box:GetName() and _G[box:GetName() .. part])
    if tex and tex.SetVertexColor then pcall(tex.SetVertexColor, tex, r, g, b) end
  end
end

local function Reset()
  for k, v in pairs(ns.defaults) do ns.db.settings[k] = v end
  ns.Print("settings back to defaults")
  Changed()
end

local function AskReset()
  if type(StaticPopup_Show) ~= "function" or type(StaticPopupDialogs) ~= "table" then
    Reset()
    return
  end
  StaticPopupDialogs.GOLDSMITH_RESET_SETTINGS = StaticPopupDialogs.GOLDSMITH_RESET_SETTINGS or {
    text = "Put every Goldsmith setting back to its default?",
    button1 = YES or "Yes",
    button2 = NO or "No",
    OnAccept = function() Reset() end,
    timeout = 0, whileDead = true, hideOnEscape = true,
  }
  StaticPopup_Show("GOLDSMITH_RESET_SETTINGS")
end

-- Builds the Settings tab inside the main window. L holds the window's
-- layout numbers and its Panel() helper so the tab matches the others.
function ns.CreateSettingsView(parent, L)
  local view = CreateFrame("Frame", nil, parent)
  view:SetAllPoints(parent)
  view.controls = {}
  view.footerText = string.format("%d settings  ||  saved as you change them", FIELD_COUNT)

  local hint = view:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
  hint:SetPoint("TOPLEFT", 26, L.toolbarY - 6)
  hint:SetText("Changes save as you make them. Hover any option to see what it does.")

  local colW, gap, x0 = (L.width - 36 - 10) / 2, 10, 18
  local colY = { L.top, L.top }
  local about

  local function Hover(row, f)
    if row then row.hl:Show() end
    about.text:SetText(f.help)
    about.text:SetTextColor(0.4, 1, 0.4)
    GameTooltip:SetOwner(row or view, "ANCHOR_RIGHT")
    GameTooltip:AddLine(f.label, 1, 0.82, 0)
    GameTooltip:AddLine(f.help, 1, 1, 1, true)
    GameTooltip:Show()
  end
  local function Unhover(row)
    if row then row.hl:Hide() end
    about.text:SetText(ABOUT_EMPTY)
    about.text:SetTextColor(0.7, 0.7, 0.7)
    GameTooltip:Hide()
  end

  local function AddRow(panel, f, y)
    local row = CreateFrame("Frame", nil, panel)
    row:SetPoint("TOPLEFT", 4, y)
    row:SetPoint("RIGHT", panel, "RIGHT", -4, 0)
    row:SetHeight(ROW_H)
    row:EnableMouse(true)
    row.hl = row:CreateTexture(nil, "BACKGROUND")
    row.hl:SetAllPoints()
    row.hl:SetColorTexture(L.gold[1], L.gold[2], L.gold[3], 0.18)
    row.hl:Hide()
    local label = row:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
    label:SetPoint("LEFT", 8, 0)
    label:SetJustifyH("LEFT")
    label:SetText(f.label)
    row:SetScript("OnEnter", function(self) Hover(self, f) end)
    row:SetScript("OnLeave", function(self) Unhover(self) end)

    local control
    if f.kind == "check" then
      local ok, cb = pcall(CreateFrame, "CheckButton", nil, row, "UICheckButtonTemplate")
      if not ok or not cb then cb = CreateFrame("CheckButton", nil, row, "ChatConfigCheckButtonTemplate") end
      cb:SetSize(22, 22)
      cb:SetPoint("RIGHT", -8, 0)
      cb:SetScript("OnClick", function(self)
        ns.db.settings[f.key] = self:GetChecked() and 1 or 0
        Changed()
      end)
      function cb.Load(self)
        self:SetChecked((ns.db.settings[f.key] or 0) ~= 0)
      end
      control = cb
    else
      local unit = row:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
      unit:SetPoint("RIGHT", -8, 0)
      unit:SetWidth(30)
      unit:SetJustifyH("LEFT")
      unit:SetText(f.unit or "")
      local box = CreateFrame("EditBox", nil, row, "InputBoxTemplate")
      box:SetSize(f.width or 60, 20)
      box:SetPoint("RIGHT", unit, "LEFT", -6, 0)
      box:SetAutoFocus(false)
      box:SetJustifyH("RIGHT")
      local function Save(self)
        local v = ns.SettingFromText(f, self:GetText())
        if v == nil then
          SetBoxBorder(self, 1, 0.2, 0.2)
          if C_Timer and C_Timer.After then
            C_Timer.After(2, function() SetBoxBorder(self, 1, 1, 1) end)
          end
          self:SetText(ns.SettingToText(f, ns.db.settings[f.key]))
          return
        end
        if v ~= ns.db.settings[f.key] then
          ns.db.settings[f.key] = v
          Changed()
        end
        self:SetText(ns.SettingToText(f, v))
      end
      box:SetScript("OnEnterPressed", function(self) self:ClearFocus() end)
      box:SetScript("OnEditFocusLost", Save)
      box:SetScript("OnEscapePressed", function(self)
        self:SetText(ns.SettingToText(f, ns.db.settings[f.key]))
        self:ClearFocus()
      end)
      function box.Load(self)
        if self.HasFocus and self:HasFocus() then return end
        self:SetText(ns.SettingToText(f, ns.db.settings[f.key]))
      end
      control = box
    end
    control:HookScript("OnEnter", function() Hover(row, f) end)
    control:HookScript("OnLeave", function() Unhover(row) end)
    view.controls[#view.controls + 1] = control
    return row
  end

  for _, sec in ipairs(SECTIONS) do
    local height = 28 + #sec.fields * ROW_H + (sec.note and 18 or 0) + 6
    local panel = L.Panel(view)
    panel:SetPoint("TOPLEFT", parent, "TOPLEFT", x0 + (sec.col - 1) * (colW + gap), colY[sec.col])
    panel:SetSize(colW, height)
    local heading = panel:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
    heading:SetPoint("TOPLEFT", 10, -8)
    heading:SetText(sec.title)
    for i, f in ipairs(sec.fields) do AddRow(panel, f, -24 - (i - 1) * ROW_H) end
    if sec.note then
      local note = panel:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
      note:SetPoint("TOPLEFT", 12, -26 - #sec.fields * ROW_H)
      note:SetText(sec.note)
    end
    colY[sec.col] = colY[sec.col] - height - 8
  end

  -- About this option fills the rest of the right column.
  about = L.Panel(view)
  about:SetPoint("TOPLEFT", parent, "TOPLEFT", x0 + colW + gap, colY[2])
  about:SetPoint("BOTTOMRIGHT", parent, "BOTTOMRIGHT", -18, L.bottom)
  local heading = about:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
  heading:SetPoint("TOPLEFT", 10, -8)
  heading:SetText("ABOUT THIS OPTION")
  about.text = about:CreateFontString(nil, "OVERLAY", "GameFontHighlightSmall")
  about.text:SetPoint("TOPLEFT", 10, -24)
  about.text:SetPoint("RIGHT", about, "RIGHT", -10, 0)
  about.text:SetJustifyH("LEFT")
  about.text:SetJustifyV("TOP")
  Unhover(nil)

  local reset = CreateFrame("Button", nil, view, "UIPanelButtonTemplate")
  reset:SetSize(130, 22)
  reset:SetPoint("BOTTOMLEFT", parent, "BOTTOMLEFT", 18, 14)
  reset:SetText("Reset to defaults")
  reset:SetScript("OnClick", AskReset)

  local clear = CreateFrame("Button", nil, view, "UIPanelButtonTemplate")
  clear:SetSize(100, 22)
  clear:SetPoint("LEFT", reset, "RIGHT", 6, 0)
  clear:SetText("Clear filters")
  clear:SetScript("OnClick", function()
    ns.db.filters = { search = "" }
    ns.Print("filters cleared")
    if ns.ClearSearchBox then ns.ClearSearchBox() end
    Changed()
  end)
  view.clearButton = clear

  function view.Load(self)
    for _, c in ipairs(self.controls) do c:Load() end
  end
  return view
end

-- Older code and the slash command call this; Settings is now a tab.
function ns.ShowSettings()
  ns.ShowWindow("settings")
end
