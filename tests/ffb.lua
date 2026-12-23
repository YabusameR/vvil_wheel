dofile("resource/vvil_wheel/ffb.lua")
local s=FFB.sat
assert(s(0,20,0,0)==0); assert(s(0,20,0,5)>0.3,'steered left: pushed back right'); assert(s(0,20,0,-5)<-0.3); assert(math.abs(s(0,20,0,5)+s(0,20,0,-5))<1e-9)
assert(s(0,0.5,0,20)==0,'no force when stopped'); assert(math.abs(s(0,20,0,30))<math.abs(s(0,20,0,8)),'lighter when sliding'); assert(math.abs(s(0,3,0,8))<math.abs(s(0,20,0,8)))
-- drifting to the right with wheels straight: the wheel wants to turn towards the slide (right)
assert(s(3,20,0,0)>0,'follows the slide')
for a=-40,40 do for vx=-20,20,5 do assert(math.abs(s(vx,30,0,a))<=1) end end
print('telemetry ok')
