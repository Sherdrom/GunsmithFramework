local function read(name)
    local file = assert(io.open(".AssemblyCSharpSource/GunsmithFramework/ClientProject/ClientSource/" .. name))
    local source = file:read("*a")
    file:close()
    return source
end

local hooks = read("GunsmithHooks.cs")
assert(hooks:find('"GunsmithFrameworkClearRuntimeState"', 1, true))
assert(hooks:find('"GunsmithFrameworkDebugSpriteState"', 1, true))
local patch = read("GunsmithSpritePatch.cs")
assert(patch:find("nameof(Item.Remove)", 1, true))
assert(patch:find("nameof(GameSession.EndRound)", 1, true))
print("Lua and game lifecycle hooks remain registered")
