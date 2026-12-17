#include "FxDumperT6.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <format>
#include <iterator>
#include <ostream>
#include <string>
#include <vector>

using namespace T6;

// Sources for the values used here:
// - T6 structs: src/Common/Game/T6/T6_Assets.h
// - T6 FxElemDef flag bits: https://codresearch.dev/index.php/FX_Asset_(BO2)
// - BO3 .efx key order and flag names: Wraith-made BO2 effects in BO3 share/raw/fx/BO2 (fx_jetgun_*.efx)
//
// Conversion rules below were checked against Wraith's BO2->BO3 conversions of the same effects
// (fx_jetgun_on, _on_view, _kill, _kill_view, _overheat_os from zm_transit): every graph point matched.
// Marked "CHECK": not covered by that test data (world velocity, collision box, unseen packed values).

namespace
{
    // T6 FxElemDef::flags (codresearch.dev, FX Asset (BO2))
    constexpr uint32_t ELEM_SPAWN_RELATIVE_TO_EFFECT = 0x2;
    constexpr uint32_t ELEM_SPAWN_FRUSTUM_CULL = 0x4;
    constexpr uint32_t ELEM_SPAWN_OFFSET_MASK = 0x30;
    constexpr uint32_t ELEM_SPAWN_OFFSET_SPHERE = 0x10;
    constexpr uint32_t ELEM_SPAWN_OFFSET_CYLINDER = 0x20;
    constexpr uint32_t ELEM_RUN_MASK = 0xC0;
    constexpr uint32_t ELEM_RUN_RELATIVE_TO_SPAWN = 0x40;
    constexpr uint32_t ELEM_RUN_RELATIVE_TO_EFFECT = 0x80;
    constexpr uint32_t ELEM_RUN_RELATIVE_TO_OFFSET = 0xC0;
    constexpr uint32_t ELEM_DIE_ON_TOUCH = 0x200;
    constexpr uint32_t ELEM_DRAW_PAST_FOG = 0x400;
    constexpr uint32_t ELEM_BLOCK_SIGHT = 0x1000;
    constexpr uint32_t ELEM_USE_BILLBOARD_PIVOT = 0x200000;
    constexpr uint32_t ELEM_USE_GAUSSIAN_CLOUD = 0x400000;
    constexpr uint32_t ELEM_USE_ROTATION_AXIS = 0x800000;
    constexpr uint32_t ELEM_NONUNIFORM_SCALE = 0x10000000;
    constexpr uint32_t ELEM_IS_MATURE_CONTENT = 0x80000000; // Wraith writes "isMatureContent" for this bit
    // Bits seen set in zm_transit effects that Wraith writes no keyword for:
    constexpr uint32_t ELEM_NO_BO3_KEYWORD = 0x01000000 | 0x04000000;

    constexpr uint32_t KNOWN_ELEM_FLAGS = ELEM_SPAWN_RELATIVE_TO_EFFECT | ELEM_SPAWN_FRUSTUM_CULL | ELEM_SPAWN_OFFSET_MASK | ELEM_RUN_MASK
                                          | ELEM_DIE_ON_TOUCH | ELEM_DRAW_PAST_FOG | ELEM_BLOCK_SIGHT | ELEM_USE_BILLBOARD_PIVOT
                                          | ELEM_USE_GAUSSIAN_CLOUD | ELEM_USE_ROTATION_AXIS | ELEM_NONUNIFORM_SCALE
                                          | ELEM_IS_MATURE_CONTENT | ELEM_NO_BO3_KEYWORD;

    constexpr float RAD_TO_DEG = 57.29577951308232f;

    std::string F(const float v)
    {
        return std::format("{:.6f}", v);
    }

    std::string CleanName(const char* name)
    {
        if (name == nullptr)
            return "";
        if (name[0] == ',')
            return std::string(name + 1);
        return std::string(name);
    }

    // BO3 keyword for each T6 element type. Only types seen in real Wraith BO2->BO3 files are written.
    const char* TypeKeyword(const int elemType)
    {
        switch (elemType)
        {
        case FX_ELEM_TYPE_SPRITE_BILLBOARD:
            return "billboardSprite";
        case FX_ELEM_TYPE_SPRITE_ROTATED:
            return "rotatedSprite";
        case FX_ELEM_TYPE_TAIL:
            return "tail";
        case FX_ELEM_TYPE_LINE:
            return "line";
        case FX_ELEM_TYPE_CLOUD:
            return "cloud";
        case FX_ELEM_TYPE_MODEL:
            return "model";
        case FX_ELEM_TYPE_OMNI_LIGHT:
            return "light";
        case FX_ELEM_TYPE_RUNNER:
            return "runner";
        default:
            return nullptr; // oriented sprite, trail, spot light, sound, decal: BO3 format not confirmed yet
        }
    }

    const char* TypeName(const int elemType)
    {
        static const char* names[]{"SPRITE_BILLBOARD", "SPRITE_ORIENTED", "SPRITE_ROTATED", "TAIL",  "LINE",  "TRAIL", "CLOUD",
                                   "MODEL",            "OMNI_LIGHT",      "SPOT_LIGHT",     "SOUND", "DECAL", "RUNNER"};
        if (elemType >= 0 && elemType < static_cast<int>(std::size(names)))
            return names[elemType];
        return "UNKNOWN";
    }

    // One graph: curve A = base, curve B = base + amplitude, sampled at t = i / intervals.
    // Written as "scale" + values divided by scale, like the Wraith files do.
    void WriteGraph(std::ostream& s, const char* key, const std::vector<float>& a, const std::vector<float>& b)
    {
        float scale = 0.0f;
        for (const auto v : a)
            scale = std::max(scale, std::fabs(v));
        for (const auto v : b)
            scale = std::max(scale, std::fabs(v));

        const auto count = a.size();
        s << '\t' << key << ' ' << F(scale) << "\n\t{\n";
        for (const auto* curve : {&a, &b})
        {
            s << "\t\t{\n";
            for (size_t i = 0; i < count; i++)
            {
                const float t = count > 1 ? static_cast<float>(i) / static_cast<float>(count - 1) : 0.0f;
                const float v = scale != 0.0f ? (*curve)[i] / scale : 0.0f;
                s << "\t\t\t" << F(t) << ' ' << F(v) << '\n';
            }
            s << "\t\t}\n";
        }
        s << "\t};\n";
    }

    // colour bytes are R, G, B, A (confirmed against Wraith files)
    void WriteColorGraph(std::ostream& s, const FxElemVisStateSample* samples, const size_t count)
    {
        s << "\tcolorGraph 1\n\t{\n";
        for (int curve = 0; curve < 2; curve++)
        {
            s << "\t\t{\n";
            for (size_t i = 0; i < count; i++)
            {
                const float t = count > 1 ? static_cast<float>(i) / static_cast<float>(count - 1) : 0.0f;
                s << "\t\t\t" << F(t);
                for (int c = 0; c < 3; c++)
                {
                    // second curve is the amplitude colour itself (not added to base): matches Wraith on all test points
                    const auto& col = curve == 0 ? samples[i].base.color : samples[i].amplitude.color;
                    s << ' ' << F(static_cast<float>(static_cast<unsigned char>(col[c])) / 255.0f);
                }
                s << '\n';
            }
            s << "\t\t}\n";
        }
        s << "\t};\n";
    }

    std::string ElemFlags(const uint32_t flags)
    {
        std::string out;
        auto add = [&out](const char* f)
        {
            out += ' ';
            out += f;
        };

        if (flags & ELEM_SPAWN_RELATIVE_TO_EFFECT)
            add("spawnRelative");
        if (flags & ELEM_SPAWN_FRUSTUM_CULL)
            add("spawnFrustumCull");

        switch (flags & ELEM_SPAWN_OFFSET_MASK)
        {
        case ELEM_SPAWN_OFFSET_SPHERE:
            add("spawnOffsetSphere");
            break;
        case ELEM_SPAWN_OFFSET_CYLINDER:
            add("spawnOffsetCylinder");
            break;
        default:
            add("spawnOffsetNone");
            break;
        }

        switch (flags & ELEM_RUN_MASK)
        {
        case ELEM_RUN_RELATIVE_TO_SPAWN:
            add("runRelToSpawn");
            break;
        case ELEM_RUN_RELATIVE_TO_EFFECT:
            add("runRelToEffect");
            break;
        case ELEM_RUN_RELATIVE_TO_OFFSET:
            add("runRelToOffset");
            break;
        default:
            add("runRelToWorld");
            break;
        }

        if (flags & ELEM_DRAW_PAST_FOG)
            add("drawPastFog");
        if (flags & ELEM_DIE_ON_TOUCH)
            add("dieOnTouch");
        if (flags & ELEM_BLOCK_SIGHT)
            add("blocksSight");
        if (flags & ELEM_NONUNIFORM_SCALE)
            add("nonUniformScale");
        if (flags & ELEM_USE_ROTATION_AXIS)
            add("useRotationAxis");
        if (flags & ELEM_USE_BILLBOARD_PIVOT)
            add("useBillboardPivot");
        if (flags & ELEM_USE_GAUSSIAN_CLOUD)
            add("useGaussianCloud");
        if (flags & ELEM_IS_MATURE_CONTENT)
            add("isMatureContent");

        return out;
    }

    // Names of the visuals (materials, models or effects) of one element.
    std::vector<std::string> VisualNames(const FxElemDef& elem)
    {
        std::vector<std::string> names;
        const int count = static_cast<unsigned char>(elem.visualCount);
        if (count <= 0)
            return names;

        const FxElemVisuals* list = count == 1 ? &elem.visuals.instance : elem.visuals.array;
        if (list == nullptr)
            return names;

        for (int i = 0; i < count; i++)
        {
            const auto& v = list[i];
            switch (elem.elemType)
            {
            case FX_ELEM_TYPE_MODEL:
                if (v.model)
                    names.emplace_back(CleanName(v.model->name));
                break;
            case FX_ELEM_TYPE_RUNNER:
                names.emplace_back(CleanName(v.effectDef.name));
                break;
            case FX_ELEM_TYPE_OMNI_LIGHT:
                break;
            default:
                if (v.material)
                    names.emplace_back(CleanName(v.material->info.name));
                break;
            }
        }
        return names;
    }

    void WriteRange(std::ostream& s, const char* key, const FxFloatRange& r)
    {
        s << '\t' << key << ' ' << F(r.base) << ' ' << F(r.amplitude) << ";\n";
    }

    void WriteRangeScaled(std::ostream& s, const char* key, const FxFloatRange& r, const float mul)
    {
        s << '\t' << key << ' ' << F(r.base * mul) << ' ' << F(r.amplitude * mul) << ";\n";
    }

    // Packed rotation axis: only the raw values seen in the Wraith test files are converted.
    bool RotationAxisText(const unsigned int raw, std::string& out)
    {
        switch (raw)
        {
        case 0x00000000u:
            out = "0.000000 0.000000 0.000000 1.000000";
            return true;
        case 0xA0000000u:
            out = "0.000000 0.000000 1.000000 0.000000";
            return true;
        case 0xC0040200u:
            out = "0.000000 0.707107 0.000000 -0.707107";
            return true;
        case 0xF0080000u:
            out = "0.707107 0.000000 0.000000 -0.707107";
            return true;
        default:
            out = "0.000000 0.000000 0.000000 1.000000";
            return false;
        }
    }

    void WriteIntRange(std::ostream& s, const char* key, const FxIntRange& r)
    {
        s << '\t' << key << ' ' << r.base << ' ' << r.amplitude << ";\n";
    }

    void WriteRef(std::ostream& s, const char* key, const FxEffectDefRef& ref)
    {
        s << '\t' << key << " \"" << CleanName(ref.name) << "\";\n";
    }

    void WriteElement(std::ostream& s, const FxElemDef& elem, const int index, const bool looping, const std::string& effectName)
    {
        const int type = elem.elemType;
        const auto velCount = static_cast<size_t>(static_cast<unsigned char>(elem.velIntervalCount)) + 1u;
        const auto visCount = static_cast<size_t>(static_cast<unsigned char>(elem.visStateIntervalCount)) + 1u;

        s << "{\n";
        s << "\tname \"t6_elem_" << index << "\";\n";

        // editor flags (rule taken from the Wraith files: looping elements, playOnTouch when fxOnImpact is set, playAttached when attachment is set)
        s << "\teditorFlags";
        if (looping)
            s << " looping";
        if (elem.effectOnImpact.name && elem.effectOnImpact.name[0])
            s << " playOnTouch";
        if (elem.effectOnDeath.name && elem.effectOnDeath.name[0])
            s << " playOnDeath";
        if (elem.effectAttached.name && elem.effectAttached.name[0])
            s << " playAttached";
        s << ";\n";

        const auto flags = static_cast<uint32_t>(elem.flags);
        s << "\tflags" << ElemFlags(flags) << ";\n";
        if (flags & ~KNOWN_ELEM_FLAGS)
            con::warn("FX \"{}\" element {}: unknown flag bits 0x{:X} were not written", effectName, index, flags & ~KNOWN_ELEM_FLAGS);

        WriteRange(s, "spawnRange", elem.spawnRange);
        WriteRange(s, "fadeInRange", elem.fadeInRange);
        WriteRange(s, "fadeOutRange", elem.fadeOutRange);
        s << "\tspawnFrustumCullRadius " << F(elem.spawnFrustumCullRadius) << ";\n";

        // spawn is a union: looping {intervalMsec, count} and oneShot {count.base, count.amplitude} share memory (Wraith writes both)
        s << "\tspawnLooping " << elem.spawn.looping.intervalMsec << ' ' << elem.spawn.looping.count << ";\n";
        s << "\tspawnOneShot " << elem.spawn.oneShot.count.base << ' ' << elem.spawn.oneShot.count.amplitude << ";\n";

        WriteIntRange(s, "spawnDelayMsec", elem.spawnDelayMsec);
        WriteIntRange(s, "lifeSpanMsec", elem.lifeSpanMsec);
        WriteRange(s, "spawnOrgX", elem.spawnOrigin[0]);
        WriteRange(s, "spawnOrgY", elem.spawnOrigin[1]);
        WriteRange(s, "spawnOrgZ", elem.spawnOrigin[2]);
        WriteRange(s, "spawnOffsetRadius", elem.spawnOffsetRadius);
        WriteRange(s, "spawnOffsetHeight", elem.spawnOffsetHeight);
        // T6 angles are radians -> degrees; angular velocity is radians per ms -> degrees per second
        WriteRangeScaled(s, "spawnAnglePitch", elem.spawnAngles[0], RAD_TO_DEG);
        WriteRangeScaled(s, "spawnAngleYaw", elem.spawnAngles[1], RAD_TO_DEG);
        WriteRangeScaled(s, "spawnAngleRoll", elem.spawnAngles[2], RAD_TO_DEG);
        WriteRangeScaled(s, "angleVelPitch", elem.angularVelocity[0], RAD_TO_DEG * 1000.0f);
        WriteRangeScaled(s, "angleVelYaw", elem.angularVelocity[1], RAD_TO_DEG * 1000.0f);
        WriteRangeScaled(s, "angleVelRoll", elem.angularVelocity[2], RAD_TO_DEG * 1000.0f);
        WriteRangeScaled(s, "initialRot", elem.initialRotation, RAD_TO_DEG);
        {
            std::string axis;
            if (!RotationAxisText(elem.rotationAxis, axis))
                con::warn("FX \"{}\" element {}: rotationAxis 0x{:08X} not decoded yet, wrote 0 0 0 1", effectName, index, elem.rotationAxis);
            s << "\trotationAxis " << axis << ";\n";
        }
        WriteRangeScaled(s, "gravity", elem.gravity, 100.0f);
        WriteRange(s, "elasticity", elem.reflectionFactor);
        s << "\twindinfluence " << F(elem.windInfluence) << ";\n";

        // atlas behaviour: bit 1 = startRandom (else startFixed), bit 4 = playOverLife (from Wraith files)
        const int behavior = static_cast<unsigned char>(elem.atlas.behavior);
        s << "\tatlasBehavior " << ((behavior & 1) ? "startRandom" : "startFixed") << ((behavior & 4) ? " playOverLife" : "") << ";\n";
        if (behavior & ~5)
            con::warn("FX \"{}\" element {}: atlas behavior bits 0x{:X} not written", effectName, index, behavior & ~5);
        s << "\tatlasIndex " << static_cast<int>(static_cast<unsigned char>(elem.atlas.index)) << ";\n";
        s << "\tatlasFps " << static_cast<int>(static_cast<unsigned char>(elem.atlas.fps)) << ";\n";
        s << "\tatlasLoopCount " << static_cast<int>(static_cast<unsigned char>(elem.atlas.loopCount)) << ";\n";
        s << "\tatlasColIndexBits " << static_cast<int>(static_cast<unsigned char>(elem.atlas.colIndexBits)) << ";\n";
        s << "\tatlasRowIndexBits " << static_cast<int>(static_cast<unsigned char>(elem.atlas.rowIndexBits)) << ";\n";
        // entryCountAndIndexRange: low byte = entry count (0 written as 1), high byte - 1 = index range.
        // Only high byte values 0 and 2 were in the test data.
        const int entryCount = std::max(1, elem.atlas.entryCountAndIndexRange & 0xFF);
        const int rangeByte = elem.atlas.entryCountAndIndexRange >> 8;
        s << "\tatlasEntryCount " << entryCount << ";\n";
        s << "\tatlasIndexRange " << std::max(0, rangeByte - 1) << ";\n";

        // velocity graphs: velGraph0 = local, velGraph1 = world.
        // value = raw * 1000 * velIntervalCount (matched Wraith on all 900 test points; world velocity CHECK: was all zero in test data)
        const float velMul = 1000.0f * static_cast<float>(velCount - 1u);
        const char* velKeys[2][3]{
            {"velGraph0X", "velGraph0Y", "velGraph0Z"},
            {"velGraph1X", "velGraph1Y", "velGraph1Z"}
        };
        for (int frame = 0; frame < 2; frame++)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                std::vector<float> a, b;
                for (size_t i = 0; i < velCount; i++)
                {
                    const auto& inFrame = frame == 0 ? elem.velSamples[i].local : elem.velSamples[i].world;
                    a.push_back(inFrame.velocity.base.v[axis] * velMul);
                    b.push_back((inFrame.velocity.base.v[axis] + inFrame.velocity.amplitude.v[axis]) * velMul);
                }
                WriteGraph(s, velKeys[frame][axis], a, b);
            }
        }

        // visual state graphs. Rules matched Wraith on all test points:
        // size = raw * 2, rotation = raw * (visStateIntervalCount + 1) / 2, scale = raw, second curve = base + amplitude;
        // alpha and colour second curve = amplitude value itself.
        if (elem.visSamples == nullptr)
        {
            // no visual samples (e.g. runners): Wraith writes these defaults
            s << "\trotGraph 0.000000\n\t{\n\t\t{\n\t\t\t0.000000 0.000000\n\t\t\t1.000000 0.000000\n\t\t}\n\t\t{\n\t\t\t0.000000 0.000000\n\t\t\t1.000000 0.000000\n\t\t}\n\t};\n";
            for (const auto* key : {"sizeGraph0", "sizeGraph1", "scaleGraph"})
                s << '\t' << key << " 1.000000\n\t{\n\t\t{\n\t\t\t0.000000 1.000000\n\t\t\t1.000000 0.000000\n\t\t}\n\t\t{\n\t\t\t0.000000 1.000000\n\t\t\t1.000000 0.000000\n\t\t}\n\t};\n";
            s << "\tcolorGraph 1\n\t{\n\t\t{\n\t\t\t0.000000 1.000000 1.000000 1.000000\n\t\t\t1.000000 0.000000 0.000000 0.000000\n\t\t}\n\t\t{\n\t\t\t0.000000 1.000000 1.000000 1.000000\n\t\t\t1.000000 0.000000 0.000000 0.000000\n\t\t}\n\t};\n";
            s << "\talphaGraph 1\n\t{\n\t\t{\n\t\t\t0.000000 1.000000\n\t\t\t1.000000 0.000000\n\t\t}\n\t\t{\n\t\t\t0.000000 1.000000\n\t\t\t1.000000 0.000000\n\t\t}\n\t};\n";
        }
        else
        {
            const float rotMul = static_cast<float>(visCount) / 2.0f;
            std::vector<float> rotA, rotB, s0A, s0B, s1A, s1B, scA, scB, alA, alB;
            for (size_t i = 0; i < visCount; i++)
            {
                const auto& base = elem.visSamples[i].base;
                const auto& amp = elem.visSamples[i].amplitude;
                rotA.push_back(base.rotationDelta * rotMul);
                rotB.push_back((base.rotationDelta + amp.rotationDelta) * rotMul);
                s0A.push_back(base.size[0] * 2.0f);
                s0B.push_back((base.size[0] + amp.size[0]) * 2.0f);
                s1A.push_back(base.size[1] * 2.0f);
                s1B.push_back((base.size[1] + amp.size[1]) * 2.0f);
                scA.push_back(base.scale);
                scB.push_back(base.scale + amp.scale);
                const int a0 = static_cast<unsigned char>(base.color[3]);
                const int a1 = static_cast<unsigned char>(amp.color[3]);
                alA.push_back(static_cast<float>(a0) / 255.0f);
                alB.push_back(static_cast<float>(a1) / 255.0f);
            }
            WriteGraph(s, "rotGraph", rotA, rotB);
            WriteGraph(s, "sizeGraph0", s0A, s0B);
            WriteGraph(s, "sizeGraph1", s1A, s1B);
            WriteGraph(s, "scaleGraph", scA, scB);
            WriteColorGraph(s, elem.visSamples, visCount);

            // alpha graph: written with scale 1 like the Wraith files
            s << "\talphaGraph 1\n\t{\n";
            for (const auto* curve : {&alA, &alB})
            {
                s << "\t\t{\n";
                for (size_t i = 0; i < visCount; i++)
                {
                    const float t = visCount > 1 ? static_cast<float>(i) / static_cast<float>(visCount - 1) : 0.0f;
                    s << "\t\t\t" << F(t) << ' ' << F((*curve)[i]) << '\n';
                }
                s << "\t\t}\n";
            }
            s << "\t};\n";
        }

        // lightingFrac is a byte: 63 -> 0.247059 and 127 -> 0.498039 in the Wraith files, so value / 255
        s << "\tlightingFrac " << F(static_cast<float>(static_cast<unsigned char>(elem.lightingFrac)) / 255.0f) << ";\n";

        // CHECK: collision box conversion
        s << "\tcollOffset " << F((elem.collMins.x + elem.collMaxs.x) * 0.5f) << ' ' << F((elem.collMins.y + elem.collMaxs.y) * 0.5f) << ' '
          << F((elem.collMins.z + elem.collMaxs.z) * 0.5f) << ";\n";
        s << "\tcollRadius " << F((elem.collMaxs.x - elem.collMins.x) * 0.5f) << ";\n";

        WriteRef(s, "fxOnImpact", elem.effectOnImpact);
        WriteRef(s, "fxOnDeath", elem.effectOnDeath);
        s << "\tsortOrder " << static_cast<int>(static_cast<unsigned char>(elem.sortOrder)) << ";\n";
        WriteRef(s, "emission", elem.effectEmitted);
        WriteRange(s, "emitDist", elem.emitDist);
        WriteRange(s, "emitDistVariance", elem.emitDistVariance);
        WriteRef(s, "attachment", elem.effectAttached);
        s << "\ttrailSplitDist 0;\n\ttrailScrollTime 0.000000;\n\ttrailRepeatDist 0;\n";
        s << "\talphafadetimemsec " << elem.alphaFadeTimeMsec << ";\n";
        s << "\tmaxwind_mag " << elem.maxWindStrength << ";\n";
        s << "\tmaxwind_life " << elem.lifespanAtMaxWind << ";\n";
        s << "\tmaxwind_interval " << elem.spawnIntervalAtMaxWind << ";\n";

        // u is a union: cloud density for clouds, billboard trim for everything else
        if (type == FX_ELEM_TYPE_CLOUD)
        {
            s << "\tbillboardTopWidth 1.000000;\n\tbillboardBottomWidth 1.000000;\n";
        }
        else
        {
            s << "\tbillboardTopWidth " << F(elem.u.billboard.topWidth) << ";\n";
            s << "\tbillboardBottomWidth " << F(elem.u.billboard.bottomWidth) << ";\n";
        }

        s << "\telemSpawnSound\n\t{\n";
        if (elem.spawnSound.spawnSound && elem.spawnSound.spawnSound[0])
            s << "\t\t\"" << elem.spawnSound.spawnSound << "\"\n";
        s << "\t};\n";

        if (type == FX_ELEM_TYPE_CLOUD)
            s << "\tcloudDensity " << elem.u.cloudDensityRange.base << ' ' << elem.u.cloudDensityRange.amplitude << ";\n";
        else
            s << "\tcloudDensity 1024 0;\n";

        // billboardPivot = raw * -0.5 (matched Wraith)
        s << "\tbillboardPivot " << F(elem.billboardPivot.x * -0.5f) << ' ' << F(elem.billboardPivot.y * -0.5f) << ";\n";

        // type block
        const auto* keyword = TypeKeyword(type);
        if (type == FX_ELEM_TYPE_OMNI_LIGHT)
        {
            s << '\t' << keyword << ";\n";
        }
        else
        {
            s << '\t' << keyword << "\n\t{\n";
            for (const auto& n : VisualNames(elem))
                s << "\t\t\"" << n << "\"\n";
            s << "\t};\n";
        }
        s << "}\n\n";
    }

    // Untouched T6 values, one element per block, for checking the conversion.
    void WriteRaw(std::ostream& r, const FxEffectDef& fx)
    {
        r << "effect " << CleanName(fx.name) << "\n";
        r << std::format("flags 0x{:X} efPriority {} looping {} oneShot {} emission {} msecLoopingLife {} msecNonLoopingLife {}\n",
                         fx.flags,
                         static_cast<int>(fx.efPriority),
                         fx.elemDefCountLooping,
                         fx.elemDefCountOneShot,
                         fx.elemDefCountEmission,
                         fx.msecLoopingLife,
                         fx.msecNonLoopingLife);

        const int total = fx.elemDefCountLooping + fx.elemDefCountOneShot + fx.elemDefCountEmission;
        for (int e = 0; e < total; e++)
        {
            const auto& el = fx.elemDefs[e];
            const auto velCount = static_cast<size_t>(static_cast<unsigned char>(el.velIntervalCount)) + 1u;
            const auto visCount = static_cast<size_t>(static_cast<unsigned char>(el.visStateIntervalCount)) + 1u;

            r << std::format("\nelem {} type {} ({}) flags 0x{:X}\n", e, static_cast<int>(el.elemType), TypeName(el.elemType), static_cast<uint32_t>(el.flags));
            r << std::format("spawn.raw {} {}\n", el.spawn.looping.intervalMsec, el.spawn.looping.count);
            r << std::format("spawnAngles {} {} | {} {} | {} {}\n",
                             el.spawnAngles[0].base,
                             el.spawnAngles[0].amplitude,
                             el.spawnAngles[1].base,
                             el.spawnAngles[1].amplitude,
                             el.spawnAngles[2].base,
                             el.spawnAngles[2].amplitude);
            r << std::format("angularVelocity {} {} | {} {} | {} {}\n",
                             el.angularVelocity[0].base,
                             el.angularVelocity[0].amplitude,
                             el.angularVelocity[1].base,
                             el.angularVelocity[1].amplitude,
                             el.angularVelocity[2].base,
                             el.angularVelocity[2].amplitude);
            r << std::format("initialRotation {} {}\n", el.initialRotation.base, el.initialRotation.amplitude);
            r << std::format("rotationAxis 0x{:08X}\n", el.rotationAxis);
            r << std::format("gravity {} {}\n", el.gravity.base, el.gravity.amplitude);
            r << std::format("atlas behavior {} index {} fps {} loopCount {} colBits {} rowBits {} entryCountAndIndexRange 0x{:04X}\n",
                             static_cast<int>(static_cast<unsigned char>(el.atlas.behavior)),
                             static_cast<int>(static_cast<unsigned char>(el.atlas.index)),
                             static_cast<int>(static_cast<unsigned char>(el.atlas.fps)),
                             static_cast<int>(static_cast<unsigned char>(el.atlas.loopCount)),
                             static_cast<int>(static_cast<unsigned char>(el.atlas.colIndexBits)),
                             static_cast<int>(static_cast<unsigned char>(el.atlas.rowIndexBits)),
                             el.atlas.entryCountAndIndexRange);
            r << std::format("collMins {} {} {} collMaxs {} {} {}\n", el.collMins.x, el.collMins.y, el.collMins.z, el.collMaxs.x, el.collMaxs.y, el.collMaxs.z);
            r << std::format("lightingFrac {} sortOrder {}\n",
                             static_cast<int>(static_cast<unsigned char>(el.lightingFrac)),
                             static_cast<int>(static_cast<unsigned char>(el.sortOrder)));

            uint32_t uRaw[2];
            std::memcpy(uRaw, &el.u, sizeof(uRaw));
            r << std::format("u.raw 0x{:08X} 0x{:08X}\n", uRaw[0], uRaw[1]);

            if (el.velSamples == nullptr)
                r << "velSamples null\n";
            for (size_t i = 0; el.velSamples != nullptr && i < velCount; i++)
            {
                const auto& v = el.velSamples[i];
                r << std::format("vel[{}] local v {} {} {} amp {} {} {} | world v {} {} {} amp {} {} {}\n",
                                 i,
                                 v.local.velocity.base.v[0],
                                 v.local.velocity.base.v[1],
                                 v.local.velocity.base.v[2],
                                 v.local.velocity.amplitude.v[0],
                                 v.local.velocity.amplitude.v[1],
                                 v.local.velocity.amplitude.v[2],
                                 v.world.velocity.base.v[0],
                                 v.world.velocity.base.v[1],
                                 v.world.velocity.base.v[2],
                                 v.world.velocity.amplitude.v[0],
                                 v.world.velocity.amplitude.v[1],
                                 v.world.velocity.amplitude.v[2]);
            }
            if (el.visSamples == nullptr)
                r << "visSamples null\n";
            for (size_t i = 0; el.visSamples != nullptr && i < visCount; i++)
            {
                const auto& b = el.visSamples[i].base;
                const auto& a = el.visSamples[i].amplitude;
                r << std::format("vis[{}] color {} {} {} {} amp {} {} {} {} | rotDelta {} {} rotTotal {} {} size {} {} amp {} {} scale {} {}\n",
                                 i,
                                 static_cast<int>(static_cast<unsigned char>(b.color[0])),
                                 static_cast<int>(static_cast<unsigned char>(b.color[1])),
                                 static_cast<int>(static_cast<unsigned char>(b.color[2])),
                                 static_cast<int>(static_cast<unsigned char>(b.color[3])),
                                 static_cast<int>(static_cast<unsigned char>(a.color[0])),
                                 static_cast<int>(static_cast<unsigned char>(a.color[1])),
                                 static_cast<int>(static_cast<unsigned char>(a.color[2])),
                                 static_cast<int>(static_cast<unsigned char>(a.color[3])),
                                 b.rotationDelta,
                                 a.rotationDelta,
                                 b.rotationTotal,
                                 a.rotationTotal,
                                 b.size[0],
                                 b.size[1],
                                 a.size[0],
                                 a.size[1],
                                 b.scale,
                                 a.scale);
            }
        }
    }
} // namespace

namespace fx
{
    void DumperT6::DumpAsset(AssetDumpingContext& context, const XAssetInfo<AssetFx::Type>& asset)
    {
        const auto* fx = asset.Asset();
        if (fx == nullptr || fx->elemDefs == nullptr)
            return;

        const auto name = CleanName(asset.m_name.c_str());

        // raw values file
        {
            const auto rawFile = context.OpenAssetFile(std::format("fx/{}.t6raw.txt", name));
            if (rawFile)
                WriteRaw(*rawFile, *fx);
        }

        const auto efxFile = context.OpenAssetFile(std::format("fx/{}.efx", name));
        if (!efxFile)
        {
            con::error("Could not open .efx file for FX \"{}\"", name);
            return;
        }

        auto& s = *efxFile;
        s << "iwfx 2\n\n";

        const int looping = fx->elemDefCountLooping;
        const int nonEmission = fx->elemDefCountLooping + fx->elemDefCountOneShot;

        for (int e = 0; e < nonEmission; e++)
        {
            const auto& elem = fx->elemDefs[e];
            if (TypeKeyword(elem.elemType) == nullptr)
            {
                con::warn("FX \"{}\" element {}: type {} is not written yet (BO3 format for it not confirmed)", name, e, TypeName(elem.elemType));
                continue;
            }
            if (elem.velSamples == nullptr)
            {
                con::warn("FX \"{}\" element {}: no velocity samples, skipped", name, e);
                continue;
            }
            WriteElement(s, elem, e, e < looping, name);
        }

        if (fx->elemDefCountEmission > 0)
            con::warn("FX \"{}\": {} emission element(s) not written yet", name, fx->elemDefCountEmission);
    }
} // namespace fx
