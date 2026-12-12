-- Small helpers shared by the test files.
local passed, failed = 0, 0
local current = "?"

function Check(label, cond, detail)
  if cond then
    passed = passed + 1
  else
    failed = failed + 1
    io.write("  FAIL  " .. current .. ": " .. label .. (detail and ("  (" .. tostring(detail) .. ")") or "") .. "\n")
  end
end

function Near(a, b, slack)
  return type(a) == "number" and type(b) == "number" and math.abs(a - b) <= (slack or 1)
end

function Fire(ns, event, ...)
  ns.eventFrame._script_OnEvent(ns.eventFrame, event, ...)
end

-- Loads saved data and logs the test character in.
function Login(ns)
  Fire(ns, "ADDON_LOADED", "Goldsmith")
  Fire(ns, "PLAYER_LOGIN")
end

-- Every line printed to chat since the last call.
local seen = 0
function NewChat()
  local out = {}
  for i = seen + 1, #__printed do out[#out + 1] = __printed[i] end
  seen = #__printed
  return table.concat(out, "\n")
end

-- A character saved the way the addon saves them.
function AddCharacter(ns, guid, name, professions)
  local c = { name = name, class = "MAGE", professions = professions or {}, inventory = {} }
  ns.db.characters[guid] = c
  return c
end

-- Runs each function in Tests in order, each in its own pcall.
function RunTests(ns)
  for _, t in ipairs(Tests) do
    current = t[1]
    local ok, err = pcall(t[2], ns)
    if not ok then
      failed = failed + 1
      io.write("  ERROR " .. current .. ": " .. tostring(err) .. "\n")
    end
  end
  return passed, failed
end
