#pragma once

#include "Dumping/AssetDumpingContext.h"
#include "Zone/ZoneTypes.h"

#include <string>
#include <unordered_set>
#include <vector>

enum class ImageOutputFormat_e
{
    DDS,
    IWI,
    PNG,

    COUNT
};

const char* GetImageOutputFormatName(ImageOutputFormat_e imageOutputFormat);

enum class ModelOutputFormat_e
{
    XMODEL_EXPORT,
    XMODEL_BIN,
    OBJ,
    GLTF,
    GLB
};

class ObjWriting
{
public:
    static class Configuration_t
    {
    public:
        std::vector<bool> AssetTypesToHandleBitfield;
        // When not empty, only assets with these names are dumped (Unlinker --asset-list).
        std::unordered_set<std::string> AssetNamesToHandle;

        ImageOutputFormat_e ImageOutputFormat = ImageOutputFormat_e::DDS;
        ModelOutputFormat_e ModelOutputFormat = ModelOutputFormat_e::GLB;
        // When not empty, material names written into dumped models lose their folder part ("mc/")
        // and get this prefix (Unlinker --model-material-prefix). Used for Black Ops 3 GDTs.
        std::string ModelMaterialPrefix;
        // Unlinker --xanim-json: also write xanim_json/<name>.json with the raw anim track data.
        bool XAnimJson = false;
        bool MenuLegacyMode = false;

    } Configuration;

    static bool ShouldHandleAssetType(asset_type_t assetType);
    static bool ShouldHandleAssetName(const std::string& assetName);
};
