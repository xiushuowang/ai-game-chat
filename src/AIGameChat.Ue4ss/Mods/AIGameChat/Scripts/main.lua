-- AIGameChat - UE4SS 状态导出模组（夏之音 / GalHome，UE5.2）
--
-- 作用：每 5 秒读取一次游戏状态（好感度/等级/情色值/金钱/时间/天气/剧情标签），
-- 写入 <ue4ss 工作目录>/AIGameChat_state.json，供外部的 AIGameChat C# 适配器读取。
--
-- 这是「UE 引擎的 L2 运行时桥」：UE4SS 注入游戏进程，Lua 用 UE 反射调 UFunction，
-- 把状态落到一个文件；C# 侧（UeStateFileAdapter）再把这个 JSON 映射成标准 GameContext。
-- 不修改游戏任何状态，只读。

local function callf(obj, fname)
    local out = {}
    local ok = pcall(function() obj[fname](obj, out) end)
    if not ok then return nil end
    for _, v in pairs(out) do
        local t = type(v)
        if t == "number" or t == "string" or t == "boolean" then return v end
        local ok2, str = pcall(function() return v:ToString() end)
        if ok2 and type(str) == "string" then return str end
        return nil
    end
    return nil
end

local function num(v, def)
    if type(v) == "number" then return v end
    if type(v) == "string" then
        local n = tonumber(v)
        if n then return n end
    end
    return def or 0
end

local function esc(s)
    s = tostring(s or "")
    s = s:gsub("\\", "\\\\"):gsub('"', '\\"'):gsub("\n", "\\n"):gsub("\r", "")
    return s
end

local lastPayload = nil

-- 枚举 → 名字（顺序取自 DumpAllObjects：EWeatherTag / ETimeTag 的枚举项顺序，从 0 开始）
local WEATHER_NAMES = { "Default", "Sunny", "Rainy", "Thunder" }
local TIMEPHASE_NAMES = { "Default", "Morning", "Noon", "Evening", "Night" }
local function nameOf(tbl, v)
    local n = tonumber(v)
    if n and tbl[n + 1] then return tbl[n + 1] end
    if type(v) == "string" then return v end
    return ""
end

-- 状态文件路径候选：
--  1) 相对路径（进程工作目录；用 start_with_ai.bat / 计划任务启动时 = Binaries/Win64）
--     —— 中文目录名在 Lua 里会被 UE4SS 的路径编码搞乱，所以相对路径最稳
--  2) 脚本所在目录的 ../../../（= ue4ss/）—— 纯 ASCII 路径时可用
local function stateCandidates()
    local list = { "AIGameChat_state.json" }
    local ok, info = pcall(function() return debug.getinfo(1, "S") end)
    if ok and info and info.source then
        local src = info.source:gsub("^@", "")
        local dir = src:match("^(.*)[/\\]")
        if dir then list[#list + 1] = dir .. "/../../../AIGameChat_state.json" end
    end
    return list
end
local STATE_CANDIDATES = stateCandidates()
local STATE_PATH = STATE_CANDIDATES[1]
local function writeFile(text)
    for _, path in ipairs(STATE_CANDIDATES) do
        local f = io.open(path, "w")
        if f then
            f:write(text)
            f:close()
            STATE_PATH = path
            return true, nil
        end
    end
    return false, "no writable state path"
end

local function writeState()
    local st = FindFirstOf("StatusManagerSubsystemHelperBase")
    if not st then return end

    local fav = callf(st, "GetTotalFavorability")
    local lvl = callf(st, "GetFavorabilityLevel")
    local ecchiLv = callf(st, "GetEcchiLevel")
    local ecchiVal = callf(st, "GetTotalEcchiValue")
    local zeccho = callf(st, "GetZecchoValue")
    local otoko = callf(st, "GetOtokoLevel")
    local vit = callf(st, "GetVitalityStatus")
    local money = callf(st, "GetTotalMoney")

    local gt = FindFirstOf("GameTimeSubsystemHelperBase")
    local time = gt and callf(gt, "GetTime") or nil

    local stm = FindFirstOf("StoryAdvManagerSubsystemHelperBase")
    local storyTag = stm and callf(stm, "GetCurrentStoryTag") or nil

    local env = FindFirstOf("EnvironmentControlSubsystemHelperBase")
    local weather = env and callf(env, "GetWeather") or nil
    local timePhase = env and callf(env, "GetTimePhase") or nil

    local payload = string.format(
        '{"source":"ue4ss","game":"GalHome","favorability":%s,"favorabilityLevel":%d,"ecchiLevel":%d,"totalEcchiValue":%s,"zecchoValue":%s,"otokoLevel":%d,"vitalityStatus":%d,"money":%d,"time":%s,"storyTag":"%s","weather":"%s","timePhase":"%s"',
        tostring(num(fav, 0)), num(lvl, 1), num(ecchiLv, 1), tostring(num(ecchiVal, 0)), tostring(num(zeccho, 0)),
        num(otoko, 1), num(vit, 1), num(money, 0), tostring(num(time, 0)),
        esc(storyTag), esc(nameOf(WEATHER_NAMES, weather)), esc(nameOf(TIMEPHASE_NAMES, timePhase)))

    if payload == lastPayload then return end
    lastPayload = payload

    local json = payload .. ',"ts":' .. tostring(os and os.time and os.time() or 0) .. '}'
    local ok, wrote, err = pcall(writeFile, json)
    if not ok or not wrote then
        print("[AIGameChat] write state failed: " .. tostring(wrote) .. " " .. tostring(err) .. "\n")
    end
end

LoopAsync(5000, function()
    local ok, err = pcall(writeState)
    if not ok then print("[AIGameChat] tick ERR: " .. tostring(err) .. "\n") end
end)
print("[AIGameChat] state exporter loaded\n")
