-- Goldsmith: crafting cooldowns (Mooncloth, transmutes, salt and the like).
-- A cooldown craft can only be made once per cooldown by each character who
-- knows it, so the plan counts it that way instead of "crafts per day".
-- Transmutes share one cooldown, so a character gets one transmute, total.
local addonName, ns = ...

local HOUR, DAY = 3600, 86400

-- Used only until the game shows the real timer (after you craft one once).
local ASSUMED = {
  { match = "^mooncloth$", len = 4 * DAY },
  { match = "^transmute", len = 2 * DAY, group = "transmute" },
  { match = "^refined deeprock salt$", len = 3 * DAY },
}

local function Assumed(name)
  local n = (name or ""):lower()
  for _, a in ipairs(ASSUMED) do
    if n:find(a.match) then return a.len, a.group end
  end
  return nil
end

function ns.AssumedCooldown(name)
  return (Assumed(name))
end

-- Group name for recipes that share a cooldown.
function ns.CooldownGroup(r)
  if not r then return nil end
  if r.cdGroup then return r.cdGroup end
  local _, group = Assumed(r.name)
  return group
end

-- Reads a recipe's cooldown while its profession window is open. `old` is
-- the same recipe from the last sync, so a timer seen before is kept.
function ns.ReadCooldown(recipeID, r, old)
  local now = time()
  local len, source
  if old and old.cdLen and old.cdSource ~= "assumed" then len, source = old.cdLen, old.cdSource end

  if type(GetSpellBaseCooldown) == "function" then
    local ok, ms = pcall(GetSpellBaseCooldown, recipeID)
    if ok and type(ms) == "number" and ms >= 60000 then
      len, source = ms / 1000, "game"
    end
  end

  local T = C_TradeSkillUI
  if T and type(T.GetRecipeCooldown) == "function" then
    local ok, remaining, isDay, _, maxCharges = pcall(T.GetRecipeCooldown, recipeID)
    if ok then
      if type(remaining) == "number" and remaining > 0 then
        r.cdReady = now + remaining
        -- The timer right after crafting is the cooldown, rounded up to the hour.
        local seen = math.ceil(remaining / HOUR) * HOUR
        if source ~= "game" and (not len or seen > len) then len, source = seen, "seen" end
      end
      if isDay and not len then len, source = DAY, "game" end
      if type(maxCharges) == "number" and maxCharges > 0 then r.cdCharges = maxCharges end
    end
  end

  -- Keep a ready time from the last sync if it's still in the future.
  if not r.cdReady and old and old.cdReady and old.cdReady > now then r.cdReady = old.cdReady end

  if not len then
    local a, group = Assumed(r.name)
    if a then len, source = a, "assumed" end
    r.cdGroup = group
  else
    local _, group = Assumed(r.name)
    r.cdGroup = group
  end
  r.cdLen, r.cdSource = len, source
end

-- "4d", "1d 6h", "3h", "20m"
function ns.FormatCooldown(sec)
  sec = math.max(0, sec or 0)
  if sec >= DAY then
    local d, h = math.floor(sec / DAY), math.floor((sec % DAY) / HOUR + 0.5)
    if h == 24 then d, h = d + 1, 0 end
    return h > 0 and (d .. "d " .. h .. "h") or (d .. "d")
  end
  if sec >= HOUR then return math.floor(sec / HOUR + 0.5) .. "h" end
  return math.max(1, math.floor(sec / 60 + 0.5)) .. "m"
end

-- Seconds until this character can craft it again; 0 when ready.
function ns.CooldownLeft(r)
  if not r or not r.cdReady then return 0 end
  return math.max(0, r.cdReady - time())
end

local SOURCE_TEXT = { game = "from the game", seen = "from your last craft", assumed = "assumed until you craft one" }
function ns.CooldownSourceText(r)
  return SOURCE_TEXT[r and r.cdSource] or ""
end
