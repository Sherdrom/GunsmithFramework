local function read(name)
    local file = assert(io.open(".AssemblyCSharpSource/GunsmithFramework/ClientProject/ClientSource/" .. name))
    local source = file:read("*a")
    file:close()
    return source
end

local runtime = read("../../SharedProject/SharedSource/GunsmithRuntime.cs")
assert(runtime:find("GunsmithApi.RemoveState(item)", 1, true))
assert(runtime:find("ApplyVisuals(item, state, signature, stats)", 1, true))
local patch = read("GunsmithSpritePatch.cs")
assert(patch:find("nameof(Item.Remove)", 1, true))
assert(patch:find("nameof(GameSession.EndRound)", 1, true))
print("C# sprite state follows item and round lifecycle")
