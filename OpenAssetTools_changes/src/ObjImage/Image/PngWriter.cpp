#include "PngWriter.h"

#include "Image/Compression/ImageDecompressor.h"
#include "Image/TextureConverter.h"

#include "stb_image_write.h"

#include <algorithm>
#include <cstdint>
#include <cstring>
#include <memory>
#include <vector>

using namespace image;

namespace
{
    void WriteToStream(void* context, void* data, const int size)
    {
        static_cast<std::ostream*>(context)->write(static_cast<const char*>(data), size);
    }

    // Returns a texture in a byte-per-channel format that can be written as PNG.
    // Returns nullptr when the input texture can be used as it is.
    std::unique_ptr<Texture> ConvertForPng(const Texture* texture, bool& failed)
    {
        failed = false;

        switch (texture->GetFormat()->GetId())
        {
        case ImageFormatId::R8_G8_B8_A8:
        case ImageFormatId::R8:
        case ImageFormatId::R8_A8:
        case ImageFormatId::A8:
            return nullptr;

        case ImageFormatId::BC1:
        case ImageFormatId::BC2:
        case ImageFormatId::BC3:
        case ImageFormatId::BC5:
        case ImageFormatId::BC4:
        {
            auto* decompressor = ImageDecompressor::GetDecompressorForFormat(texture->GetFormat()->GetId());
            if (!decompressor)
            {
                failed = true;
                return nullptr;
            }

            // BC4 has one channel, so it is decompressed to greyscale.
            const ImageFormat* target = texture->GetFormat()->GetId() == ImageFormatId::BC4 ? static_cast<const ImageFormat*>(&format::R8)
                                                                                            : static_cast<const ImageFormat*>(&format::R8_G8_B8_A8);
            auto result = decompressor->Decompress(*texture, target);
            failed = result == nullptr;
            return result;
        }

        case ImageFormatId::B8_G8_R8:
        case ImageFormatId::B8_G8_R8_X8:
        case ImageFormatId::B8_G8_R8_A8:
        {
            TextureConverter converter(texture, &format::R8_G8_B8_A8);
            auto result = converter.Convert();
            failed = result == nullptr;
            return result;
        }

        default:
            failed = true;
            return nullptr;
        }
    }
} // namespace

namespace image
{
    bool PngWriter::SupportsImageFormat(const ImageFormat* imageFormat)
    {
        switch (imageFormat->GetId())
        {
        case ImageFormatId::B8_G8_R8:
        case ImageFormatId::B8_G8_R8_X8:
        case ImageFormatId::R8_G8_B8_A8:
        case ImageFormatId::B8_G8_R8_A8:
        case ImageFormatId::A8:
        case ImageFormatId::R8:
        case ImageFormatId::R8_A8:
        case ImageFormatId::BC1:
        case ImageFormatId::BC2:
        case ImageFormatId::BC3:
        case ImageFormatId::BC4:
        case ImageFormatId::BC5:
            return true;

        default:
            return false;
        }
    }

    std::string PngWriter::GetFileExtension()
    {
        return ".png";
    }

    void PngWriter::DumpImage(std::ostream& stream, const Texture* texture)
    {
        bool failed = false;
        const auto converted = ConvertForPng(texture, failed);
        if (failed)
            return;

        const Texture* source = converted ? converted.get() : texture;

        const auto width = static_cast<int>(source->GetWidth());
        const auto faceHeight = static_cast<int>(source->GetHeight());
        if (width <= 0 || faceHeight <= 0 || source->GetBufferForMipLevel(0, 0) == nullptr)
            return;

        int components;
        switch (source->GetFormat()->GetId())
        {
        case ImageFormatId::R8:
            components = 1;
            break;
        case ImageFormatId::R8_A8:
        case ImageFormatId::A8: // written as white with the alpha channel
            components = 2;
            break;
        default:
            components = 4;
            break;
        }

        // MrLednor's Model Porter: a cube map (sky) is written with all its faces, one under another
        // (face 0 at the top, then 1..5: +X -X +Y -Y +Z -Z), instead of face 0 only.
        const auto faceCount = std::max(1, source->GetFaceCount());
        const auto height = faceHeight * faceCount;
        const auto facePixels = static_cast<size_t>(width) * static_cast<size_t>(faceHeight);
        const auto inComponents = source->GetFormat()->GetId() == ImageFormatId::A8 ? 1u : static_cast<size_t>(components);

        std::vector<uint8_t> all(facePixels * static_cast<size_t>(faceCount) * static_cast<size_t>(components));
        for (auto face = 0; face < faceCount; face++)
        {
            const auto* in = source->GetBufferForMipLevel(0, face);
            if (in == nullptr)
                return;
            auto* out = all.data() + facePixels * static_cast<size_t>(face) * static_cast<size_t>(components);
            if (source->GetFormat()->GetId() == ImageFormatId::A8)
            {
                for (size_t i = 0; i < facePixels; i++)
                {
                    out[i * 2u] = 0xFF;
                    out[i * 2u + 1u] = in[i];
                }
            }
            else
                std::memcpy(out, in, facePixels * inComponents);
        }
        const auto* pixels = all.data();

        stbi_write_png_to_func(WriteToStream, &stream, width, height, components, pixels, width * components);
    }
} // namespace image
