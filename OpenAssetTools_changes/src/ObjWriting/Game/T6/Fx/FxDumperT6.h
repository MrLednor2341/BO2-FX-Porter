#pragma once

#include "Dumping/AbstractAssetDumper.h"
#include "Game/T6/T6.h"

namespace fx
{
    // Dumps T6 (BO2) FxEffectDef assets as BO3 .efx text files ("iwfx 2"),
    // plus a ".t6raw.txt" file next to each one with the untouched T6 values (for checking the conversion).
    class DumperT6 final : public AbstractAssetDumper<T6::AssetFx>
    {
    protected:
        void DumpAsset(AssetDumpingContext& context, const XAssetInfo<T6::AssetFx::Type>& asset) override;
    };
} // namespace fx
