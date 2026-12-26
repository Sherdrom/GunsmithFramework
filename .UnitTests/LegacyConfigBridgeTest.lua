local savedDofile = dofile
local exports, callbacks = {}, {}
Hook = {
    Add = function(name, _, fn) callbacks[name] = fn end,
    Call = function(name, data)
        assert(name == "GunsmithFrameworkRegisterLegacyConfig")
        exports[#exports + 1] = data
    end
}
json = { serialize = function(value) return value end }
GunsmithFramework = { ScriptPath = "Lua/Scripts/Gunsmith" }
dofile = function(path)
    assert(path == "old/config.lua", "Unexpected Lua file " .. path)
    local api = GunsmithFramework
    assert(api.CurrentPackage().id == "old")
    api.Config.parts.handguard = { type = "handguard" }
    api.Config.exclusiveGroups["old:short"] = { "old:long" }
    api.Config.npcPresets.profiles.test = { weapon = "oldgun" }
end
savedDofile("Lua/Scripts/Gunsmith/Main.lua")
GunsmithFramework.RegisterPackage({ modDir = "Examples/ThirdPartyXml", entry = "skip.lua" })
assert(#exports == 0)
GunsmithFramework.RegisterPackage({ modDir = "old", entry = "config.lua", id = "old" })
assert(#exports == 1 and exports[1].id == "old")
assert(exports[1].parts.handguard.type == "handguard")
assert(exports[1].exclusiveGroups["old:short"][1] == "old:long")
assert(exports[1].npcPresets.test.weapon == "oldgun")
callbacks.GunsmithFrameworkExportLegacyConfigs()
assert(#exports == 2 and exports[2].id == "old")
assert(GunsmithFramework.Runtime == nil and GunsmithFramework.Hooks == nil)
dofile = savedDofile
print("Only legacy entries execute, and config snapshots can be replayed")
