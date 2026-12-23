-- ハンコンの値は html(ブラウザの Gamepad API)が読み、ここで運転の操作に変える。
-- 触っていないときは何もしないので、キーボードやパッドの運転はそのまま使える
local input = { steer = 0.0, gas = 0.0, brake = 0.0, buttons = {} }
local enabled, lastAt, isOpen, linked = false, 0, false, false
-- 割り当てられる操作 -> GTAの操作番号
local ACTION = { handbrake = 76, horn = 86, look = 26, camera = 0, lights = 74, use = 38 }

local function saved()
    local ok, s = pcall(json.decode, GetResourceKvpString('wheel') or '')
    return ok and type(s) == 'table' and s or nil
end

local function send(open)
    isOpen = open
    SetNuiFocus(open, open)
    SendNUIMessage({ type = open and 'open' or 'settings', settings = saved() })
end

local function drive()
    CreateThread(function()
        while enabled do
            local ped = PlayerPedId()
            local veh = GetVehiclePedIsIn(ped, false)
            if veh == 0 or GetPedInVehicleSeat(veh, -1) ~= ped or isOpen then
                Wait(250)
            else
                -- 読み取りが止まったら(抜けた・画面が落ちた)、踏みっぱなしにしない
                if GetGameTimer() - lastAt < 1500 then
                    if input.steer ~= 0 then SetControlNormal(0, 59, input.steer + 0.0) end
                    if input.gas > 0 then SetControlNormal(0, 71, input.gas + 0.0) end
                    if input.brake > 0 then SetControlNormal(0, 72, input.brake + 0.0) end
                    for name, on in pairs(input.buttons) do
                        if on and ACTION[name] then SetControlNormal(0, ACTION[name], 1.0) end
                    end
                end
                Wait(0)
            end
        end
    end)
end

local function apply()
    local s = saved()
    local on = s ~= nil and s.enabled == true
    if on and not enabled then enabled = true drive() elseif not on then enabled = false end
end

RegisterNUICallback('ready', function(_, cb) cb(1) send(false) apply() end)
RegisterNUICallback('input', function(d, cb)
    cb(1)
    lastAt = GetGameTimer()
    input.steer = math.max(-1.0, math.min(1.0, tonumber(d.steer) or 0))
    input.gas = math.max(0.0, math.min(1.0, tonumber(d.gas) or 0))
    input.brake = math.max(0.0, math.min(1.0, tonumber(d.brake) or 0))
    input.buttons = type(d.buttons) == 'table' and d.buttons or {}
end)
-- PC側のアプリとつながっているあいだだけ、車の動きを送る
RegisterNUICallback('link', function(d, cb)
    cb(1)
    local on = d.on == true
    if on == linked then return end
    linked = on
    if not on then return end
    CreateThread(function()
        local idle = 0
        while linked do
            local ped = PlayerPedId()
            local veh = GetVehiclePedIsIn(ped, false)
            if enabled and not isOpen and not IsPauseMenuActive() and veh ~= 0 and GetPedInVehicleSeat(veh, -1) == ped and GetIsVehicleEngineRunning(veh) then
                SendNUIMessage({ type = 'tel', v = FFB.read(veh) })
                idle = 0
                Wait(0)
            else
                -- 乗っていないあいだは、力を抜いて、つながりだけ保つ
                if idle <= GetGameTimer() then idle = GetGameTimer() + 1000 SendNUIMessage({ type = 'tel', v = '0,0,0,0,0' }) end
                Wait(100)
            end
        end
    end)
end)
RegisterNUICallback('save', function(d, cb) cb(1) SetResourceKvp('wheel', json.encode(d)) apply() end)
RegisterNUICallback('log', function(d, cb) cb(1) print('[vvil_wheel] ' .. tostring(d.text):sub(1, 600)) end)
RegisterNUICallback('close', function(_, cb) cb(1) send(false) end)
RegisterCommand('wheel', function() send(true) end, false)
TriggerEvent('chat:addSuggestion', '/wheel', 'ハンドルコントローラーの設定')
AddEventHandler('onResourceStop', function(r) if r == GetCurrentResourceName() and isOpen then SetNuiFocus(false, false) end end)
