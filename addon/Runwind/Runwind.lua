-- Runwind: turns on combat logging, with advanced detail, for every 5-player dungeon so that Runwind can record
-- every Mythic+ key. It has no options: Runwind decides what to do with the log.
--
-- Trimmed from SimpleCombatLogger by Chris Sutcliff, commit d699b51d79c42f83db36a4db566cc7292f69d2c7
-- (https://github.com/csutcliff/SimpleCombatLogger), which is in the public domain (the Unlicense).
-- Runwind's THIRD_PARTY_NOTICES.md lists it.
--
--   On:  inside any 5-player dungeon at any difficulty, when the keystone slot opens, and at the key's start.
--   Off: 30 seconds after leaving instances for the open world. Raids, PvP and delves are left alone.
--   Advanced Combat Logging is ticked at every login, with one chat line. Runwind never edits Config.wtf.

local STOP_DELAY = 30

-- Declared in the TOC and left empty: a later version may report game info through it.
RunwindDB = RunwindDB or {}

local stopTimer

local function Say(text)
    print("|cff33ccffRunwind:|r " .. text)
end

local function IsLogging()
    return LoggingCombat() and true or false
end

local function CancelStop()
    if stopTimer then
        stopTimer:Cancel()
        stopTimer = nil
    end
end

local function StartLogging()
    CancelStop()
    if not IsLogging() then
        LoggingCombat(true)
        Say("Combat logging on.")
    end
end

-- Only the open world turns it off: whatever else you are in (a raid, a battleground, a delve) is left as it is.
local function StopLoggingNow()
    stopTimer = nil
    local _, instanceType = GetInstanceInfo()
    if (instanceType == nil or instanceType == "none") and IsLogging() then
        LoggingCombat(false)
        Say("Combat logging off.")
    end
end

local function StopLoggingSoon()
    if IsLogging() and not stopTimer then
        stopTimer = C_Timer.NewTimer(STOP_DELAY, StopLoggingNow)
    end
end

local function CheckInstance()
    local _, instanceType, _, _, maxPlayers = GetInstanceInfo()
    if instanceType == "party" and maxPlayers and maxPlayers <= 5 then
        StartLogging()
    elseif instanceType == nil or instanceType == "none" then
        StopLoggingSoon()
    else
        -- Raids, PvP and delves are not ours; a stop that was waiting is for the open world only.
        CancelStop()
    end
end

local frame = CreateFrame("Frame")
frame:RegisterEvent("PLAYER_LOGIN")
frame:RegisterEvent("PLAYER_ENTERING_WORLD")
frame:RegisterEvent("ZONE_CHANGED_NEW_AREA")
frame:RegisterEvent("UPDATE_INSTANCE_INFO")
frame:RegisterEvent("PLAYER_DIFFICULTY_CHANGED")
frame:RegisterEvent("CHALLENGE_MODE_KEYSTONE_RECEPTABLE_OPEN")
frame:RegisterEvent("CHALLENGE_MODE_START")

frame:SetScript("OnEvent", function(_, event)
    if event == "PLAYER_LOGIN" then
        SetCVar("advancedCombatLogging", 1)
        Say("Advanced Combat Logging is on.")
        CheckInstance()
    elseif event == "CHALLENGE_MODE_KEYSTONE_RECEPTABLE_OPEN" or event == "CHALLENGE_MODE_START" then
        StartLogging()
    else
        CheckInstance()
    end
end)
