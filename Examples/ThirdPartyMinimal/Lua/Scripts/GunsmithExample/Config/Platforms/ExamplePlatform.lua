local platforms = GunsmithFramework.Config.platforms

platforms.example_platform = {
    canvas = { w = 128, h = 64 },
    rootSlots = {
        { path = "receiver" }
    },
    pathNameKeys = {
        receiver = "example.gunsmith.path.receiver"
    }
}
