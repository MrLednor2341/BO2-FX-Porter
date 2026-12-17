#pragma once

#include "ImageWriter.h"

namespace image
{
    // Writes the first mip level (first face) of a texture as a PNG file.
    // Block compressed formats (BC1-BC5) are decompressed first.
    class PngWriter final : public ImageWriter
    {
    public:
        bool SupportsImageFormat(const ImageFormat* imageFormat) override;
        std::string GetFileExtension() override;
        void DumpImage(std::ostream& stream, const Texture* texture) override;
    };
} // namespace image
