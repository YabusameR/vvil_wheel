-- 手ごたえ(PC側のアプリ「VVIL Wheel」用): 車の動きから、ハンドルに伝わる力のもとを計算する。
-- ここで出すのは -1〜1 の目安だけで、実際の強さはアプリの設定で決まる
FFB = {}
local last = { veh = 0, speed = 0.0, left = 0.0, right = 0.0, crash = 0, rough = 0.0 }

local function clamp(v, a, b) return v < a and a or (v > b and b or v) end

-- タイヤが滑り出すまでは強くなり、滑ると軽くなる
function FFB.grip(slip)
    local x = slip / 0.14
    local a = math.abs(x)
    if a < 0.001 then return 0.0 end
    local g = a <= 1 and a * math.exp(1 - a) or math.max(0.3, a * math.exp(1 - a))
    return x > 0 and g or -g
end

-- vx, vy: 車から見た速度(右+・前+) / yaw: 左回り+(rad/s) / steer: 前輪の切れ角(左+・度)。戻り値は右へ回す力が+
function FFB.sat(vx, vy, yaw, steer)
    if vy < 1.0 then return 0.0 end
    local slip = -math.rad(steer) - math.atan(vx - yaw * 1.4, vy)
    return clamp(-FFB.grip(slip) * math.min(1.0, vy / 12.0), -1.0, 1.0)
end

function FFB.read(veh)
    local v, r = GetEntitySpeedVector(veh, true), GetEntityRotationVelocity(veh)
    local speed, dt = GetEntitySpeed(veh), math.max(0.001, GetFrameTime())
    local left, right = 0.0, 0.0
    if GetVehicleNumberOfWheels(veh) >= 4 then
        left, right = GetVehicleWheelSuspensionCompression(veh, 0) or 0.0, GetVehicleWheelSuspensionCompression(veh, 1) or 0.0
    end
    if last.veh ~= veh then last = { veh = veh, speed = speed, left = left, right = right, crash = 0, rough = 0.0 } end
    local dl, dr = (left - last.left) / dt, (right - last.right) / dt
    local detail = clamp((dl - dr) * 0.25, -1.0, 1.0)
    last.rough = last.rough + (clamp((math.abs(dl) + math.abs(dr)) * 0.12, 0.0, 1.0) - last.rough) * math.min(1.0, dt * 8)
    local now = GetGameTimer()
    -- 急に止まった = ぶつかった
    if last.speed - speed > math.max(2.5, 60.0 * dt) then last.crash = now + 220 end
    last.speed, last.left, last.right = speed, left, right
    local air = not IsVehicleOnAllWheels(veh) and IsEntityInAir(veh)
    local sat = air and 0.0 or FFB.sat(v.x, v.y, r.z, GetVehicleSteeringAngle(veh))
    local shake = now < last.crash and 1.0 or (speed > 1.0 and last.rough or 0.0)
    return ('1,%.3f,%.3f,%.1f,%.3f'):format(sat, detail, speed, shake)
end
