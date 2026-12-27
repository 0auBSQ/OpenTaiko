---@diagnostic disable: undefined-global, undefined-field, lowercase-global
-- World.OWM3d: the OWM 3D world engine modules in one table
-- map format: docs/owm3d-map-schema.md

return {
    World     = require("World.OWM3d.core"),
    Camera    = require("World.OWM3d.camera"),
    Json      = require("World.OWM3d.json"),
    IsoMap    = require("World.OWM3d.isomap"),
    Terrain   = require("World.OWM3d.terrain"),
    NPC       = require("World.OWM3d.npc"),
    ModelIcon = require("World.OWM3d.modelicon"),   -- 3D-model preview thumbnails
    Light     = require("World.OWM3d.light"),
    Bloom     = require("World.OWM3d.bloom"),
    Rays      = require("World.OWM3d.rays"),    -- light shafts
    Focus     = require("World.OWM3d.focus"),   -- depth of field
    Air       = require("World.OWM3d.air"),     -- sky from the height of the sun
    Water     = require("World.OWM3d.watersurface"),   -- water that sees the scene below it
    Foliage   = require("World.OWM3d.foliage"),  -- plants for CreateScatter
    version   = 1,
}
