using HarmonyLib;
using OCB;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;

public class CrookedDeco : IModApi
{

    public static string PathSettings = null;

    static public Dictionary<string, CrookedConfig>
        Config = new Dictionary<string, CrookedConfig>();

    public void InitMod(Mod mod)
    {
        Log.Out("[OcbCrookedDeco] Loading OCB Crooked Deco/Tree Patch: " + GetType().ToString());
        new Harmony(GetType().ToString()).PatchAll(mod.AllAssemblies[0]);
        // ModEvents.GameStartDone.RegisterHandler(ReloadMapping);
        PathSettings = mod.Path + "/Settings/";
        ReloadConfig();
    }

    // All `.cfg` files of a folder, in a stable order
    static IEnumerable<string> GetSettingsFiles(string path)
    {
        string[] files = Directory.GetFiles(path);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            if (file.EndsWith(".cfg")) yield return file;
        }
    }

    // Settings that other mods ship, in the load order of the mods
    static IEnumerable<string> GetModSettingsFiles()
    {
        foreach (Mod mod in ModManager.GetLoadedMods())
        {
            string path = mod.Path + "/CrookedDecoConfig/";
            if (!Directory.Exists(path)) continue;
            foreach (string file in GetSettingsFiles(path))
            {
                yield return file;
            }
        }
    }

    // A faulty file of another mod must not disable all settings
    static void ReportBrokenFile(string file, Exception ex)
    {
        Log.Error("[OcbCrookedDeco] Could not load {0}: {1}", file, ex.Message);
    }

    static public void ReloadConfig()
    {
        if (PathSettings == null) return;
        if(!Directory.Exists(PathSettings))
        {
            throw new Exception("Settings directory invalid: " + PathSettings);
        }
        var nextConfig = new Dictionary<string, CrookedConfig>();
        foreach (string file in GetSettingsFiles(PathSettings))
        {
            CrookedParser.ParseConfig(file, ref nextConfig);
        }
        foreach (string file in GetModSettingsFiles())
        {
            try { CrookedParser.ParseConfig(file, ref nextConfig); }
            catch (Exception ex) { ReportBrokenFile(file, ex); }
        }
        Config = nextConfig;
    }

    static public void ReloadMapping()
    {
        if (PathSettings == null) return;
        if (!Block.BlocksLoaded) return;
        if (!Directory.Exists(PathSettings))
        {
            throw new Exception("Settings directory invalid: " + PathSettings);
        }
        var previousMappings = new Dictionary<Block, string>();
        foreach (Block block in Block.list)
        {
            if (block == null || block.Properties == null || block.Properties.Values == null) continue;
            if (block.Properties.Values.TryGetValue("DynamicTransform", out string type))
            {
                previousMappings[block] = type;
                block.Properties.Values.Remove("DynamicTransform");
            }
        }
        try
        {
            foreach (string file in GetSettingsFiles(PathSettings))
            {
                CrookedParser.ParseMapping(file);
            }
            foreach (string file in GetModSettingsFiles())
            {
                try { CrookedParser.ParseMapping(file); }
                catch (Exception ex) { ReportBrokenFile(file, ex); }
            }
        }
        catch
        {
            foreach (Block block in Block.list)
            {
                if (block == null || block.Properties == null || block.Properties.Values == null) continue;
                block.Properties.Values.Remove("DynamicTransform");
            }
            foreach (var mapping in previousMappings)
            {
                mapping.Key.Properties.Values["DynamicTransform"] = mapping.Value;
            }
            throw;
        }
    }

    // Hook into specific event (whatever works)
    // Note `ModEvents.GameStartDone` is too late!
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.createWorld))]
    public class GameManager_CreateWorld
    {
        static void Prefix()
        {
            ReloadMapping();
        }
    }

    static readonly ulong Seed = StaticRandom.RandomSeed();

    static void ApplyTransform(
        Vector3i _blockPos,
        BlockValue _blockValue,
        BlockEntityData _ebcd,
        CrookedConfig range,
        bool toppled = false)
    {
        ulong seed = Seed;
        StaticRandom.HashSeed(ref seed, _blockPos.x);
        StaticRandom.HashSeed(ref seed, _blockPos.y);
        StaticRandom.HashSeed(ref seed, _blockPos.z);
        range.AddRotation(_ebcd.transform, seed, toppled);
        range.ApplyScale(_ebcd.transform, seed);
        range.ApplyPosition(_ebcd.transform, seed);
    }

    static void Transform(
        Vector3i _blockPos,
        BlockValue _blockValue,
        BlockEntityData _ebcd,
        int Pass)
    {
        if (_ebcd.transform == null) return;
        if (_blockValue.Block.Properties.Values.TryGetValue(
            "DynamicTransform", out string dynamicTransform))
        {
            if (String.Equals(dynamicTransform, "none", StringComparison.OrdinalIgnoreCase)) return;
            if (String.Equals(dynamicTransform, "report", StringComparison.OrdinalIgnoreCase))
                Log.Warning("[OcbCrookedDeco] Reporting {0}", _blockValue.Block);
            else if (Config.TryGetValue(dynamicTransform, out CrookedConfig config))
            {
                if (config.Pass != -1 && config.Pass != Pass) return;
                bool toppled = config.IsToppled(_blockValue.rotation);
                ApplyTransform(_blockPos, _blockValue, _ebcd, config, toppled);
            }
            else
            {
                Log.Out("[OcbCrookedDeco] Crooked Type not found: {0}", dynamicTransform);
            }
        }
        // else if (_blockValue.Block.Properties.Values.TryGetString(
        //     "IsTerrainDecoration", out string deco))
        // {
        //     // We probably want at least to support these?
        //     if (!deco.EqualsCaseInsensitive("false"))
        //     {
        //         Log.Out("Unsupported Deco " + deco
        //             + " => " + _blockValue.Block
        //             + " at pass " + Pass);
        //     }
        // }
    }

    [HarmonyPatch(typeof(BlockShape), nameof(BlockShape.OnBlockEntityTransformAfterActivated))]
    public class BlockShape_OnBlockEntityTransformAfterActivated
    {
        static void Postfix(
            Vector3i _blockPos,
            BlockValue _blockValue,
            BlockEntityData _ebcd)
        {
            Transform(_blockPos, _blockValue, _ebcd, 0);
        }
    }

    [HarmonyPatch(typeof(BlockShapeModelEntity), nameof(BlockShapeModelEntity.OnBlockEntityTransformBeforeActivated))]
    public class BlockShapeModelEntity_OnBlockEntityTransformBeforeActivated
    {
        static void Postfix(
            Vector3i _blockPos,
            BlockValue _blockValue,
            BlockEntityData _ebcd)
        {
            Transform(_blockPos, _blockValue, _ebcd, 1);
        }
    }

    [HarmonyPatch(typeof(BlockShapeDistantDeco), nameof(BlockShapeDistantDeco.OnBlockEntityTransformAfterActivated))]
    public class BlockShapeDistantDeco_OnBlockEntityTransformAfterActivated
{
        static void Postfix(
            Vector3i _blockPos,
            BlockValue _blockValue,
            BlockEntityData _ebcd)
        {
            Transform(_blockPos, _blockValue, _ebcd, 2);
        }
    }

    [HarmonyPatch(typeof(BlockShapeDistantDecoTree), nameof(BlockShapeDistantDecoTree.OnBlockEntityTransformAfterActivated))]
    public class BlockShapeDistantDecoTree_OnBlockEntityTransformAfterActivated
    {
        static void Postfix(
            Vector3i _blockPos,
            BlockValue _blockValue,
            BlockEntityData _ebcd)
        {
            Transform(_blockPos, _blockValue, _ebcd, 3);
        }
    }

    // Newer versions of OcbPrettyGrass take care of the grass
    static bool HandlesGrass()
    {
        Version version = ModManager.GetMod("OcbPrettyGrass")?.Version;
        return version == null || version < new Version(0, 7);
    }

    // Position of the chunk that is being built, as
    // draw positions are relative to it
    [ThreadStatic]
    static Vector3i ChunkPos;

    [HarmonyPatch]
    public class BlockShape_renderFull
    {
        static bool Prepare() => HandlesGrass();

        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(BlockShapeGrass), "renderFull");
            yield return AccessTools.Method(typeof(BlockShapeGrassShort), "renderFull");
            yield return AccessTools.Method(typeof(BlockShapeBillboardPlant), "renderFull");
        }

        static void Prefix(Vector3i _worldPos) => ChunkPos = _worldPos;
    }

    // BlockShapeGrass/BlockShapeBillboardPlant
    [HarmonyPatch(typeof(BlockShapeBillboardPlant), nameof(BlockShapeBillboardPlant.RenderSpinMesh))]
    public class BlockShapeBillboardPlant_RenderSpinMesh
    {

        static readonly ulong Seed01 = StaticRandom.RandomSeed();
        static readonly ulong Seed02 = StaticRandom.RandomSeed();
        static readonly ulong Seed03 = StaticRandom.RandomSeed();
        static readonly ulong Seed04 = StaticRandom.RandomSeed();
        static readonly ulong Seed05 = StaticRandom.RandomSeed();

        static bool Prepare() => HandlesGrass();

        static void Prefix(Vector3 _drawPos,
            ref BlockShapeBillboardPlant.RenderData _data)
        {
            ulong seed = Seed01;
            StaticRandom.HashSeed(ref seed, Mathf.Floor(_drawPos.x + ChunkPos.x));
            StaticRandom.HashSeed(ref seed, Mathf.Floor(_drawPos.y + ChunkPos.y));
            StaticRandom.HashSeed(ref seed, Mathf.Floor(_drawPos.z + ChunkPos.z));
            _data.count += StaticRandom.RangeSquare(0,
                MeshDescription.GrassQualityPlanes, seed);
            StaticRandom.HashSeed(ref seed, Seed02);
            _data.scale *= StaticRandom.Range(0.8f, 1.2f, seed);
            StaticRandom.HashSeed(ref seed, Seed03);
            _data.rotation += StaticRandom.Range(-22.5f, 22.5f, seed);
            StaticRandom.HashSeed(ref seed, Seed04);
            _data.height *= StaticRandom.RangeSquare(0.9f, 1.3f, seed);
            StaticRandom.HashSeed(ref seed, Seed05);
            _data.sideShift *= StaticRandom.RangeSquare(0.8f, 1.2f, seed);
        }
    }

    // BlockShapeGrassShort
    [HarmonyPatch(typeof(BlockShapeBillboardPlant), nameof(BlockShapeBillboardPlant.RenderGridMesh))]
    public class BlockShapeBillboardPlant_RenderGridMesh
    {

        static readonly ulong Seed01 = StaticRandom.RandomSeed();
        static readonly ulong Seed02 = StaticRandom.RandomSeed();
        static readonly ulong Seed03 = StaticRandom.RandomSeed();
        static readonly ulong Seed04 = StaticRandom.RandomSeed();
        static readonly ulong Seed05 = StaticRandom.RandomSeed();

        static bool Prepare() => HandlesGrass();

        static void Prefix(Vector3 _drawPos,
            ref BlockShapeBillboardPlant.RenderData _data)
        {
            ulong seed = Seed01;
            StaticRandom.HashSeed(ref seed, Mathf.Floor(_drawPos.z + ChunkPos.z));
            StaticRandom.HashSeed(ref seed, Mathf.Floor(_drawPos.y + ChunkPos.y));
            StaticRandom.HashSeed(ref seed, Mathf.Floor(_drawPos.x + ChunkPos.x));
            _data.count += StaticRandom.RangeSquare(0,
                MeshDescription.GrassQualityPlanes, seed);
            StaticRandom.HashSeed(ref seed, Seed02);
            _data.scale *= StaticRandom.Range(0.8f, 1.2f, seed);
            StaticRandom.HashSeed(ref seed, Seed03);
            _data.rotation += StaticRandom.Range(-22.5f, 22.5f, seed);
            StaticRandom.HashSeed(ref seed, Seed04);
            _data.height *= StaticRandom.RangeSquare(0.9f, 1.3f, seed);
            StaticRandom.HashSeed(ref seed, Seed05);
            // Input for `sideShift` varies from 0.18 to 0.3
            _data.sideShift *= StaticRandom.RangeSquare(.8f, 1.2f, seed);
        }
    }

    // Code below is for BlockShapeNew

    [HarmonyPatch(typeof(BlockShapeNew), nameof(BlockShapeNew.renderFace))]
    public static class BlockShapeNew_renderFace
    {
        static readonly ulong Seed00 = StaticRandom.RandomSeed();
        static Quaternion DynamicRotation(Vector3i _chunkPos, Vector3 _drawPos,
            BlockValue _blockValue, Quaternion quat, out Vector3 scale)
        {
            scale = Vector3.one;
            // if (Enabled == false) return;
            if (_blockValue.Block.Properties.Values.TryGetValue(
                "DynamicTransform", out string dynamicTransform))
            {
                ulong seed = Seed00;
                if (String.Equals(dynamicTransform, "none", StringComparison.OrdinalIgnoreCase)) return quat;
                if (String.Equals(dynamicTransform, "report", StringComparison.OrdinalIgnoreCase))
                    Log.Warning("[OcbCrookedDeco] Reporting {0}", _blockValue.Block);
                else if (Config.TryGetValue(dynamicTransform, out CrookedConfig config))
                {
                    bool toppled = config.IsToppled(_blockValue.rotation);
                    StaticRandom.HashSeed(ref seed, _drawPos.x + _chunkPos.x);
                    StaticRandom.HashSeed(ref seed, _drawPos.y + _chunkPos.y);
                    StaticRandom.HashSeed(ref seed, _drawPos.z + _chunkPos.z);
                    scale = config.GetScale(seed);
                    StaticRandom.HashSeed(ref seed, seed);
                    if (config.GetRotation(toppled) is ICrookedVector rot)
                        return quat * rot.GetRotation(seed);
                }
                else
                {
                    Log.Out("[OcbCrookedDeco] Crooked Type not found: {0}", dynamicTransform);
                }
            }
            return quat;
        }
        static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var codes = new List<CodeInstruction>(instructions);
            FieldInfo rotations = typeof(BlockShapeNew).GetField(
                nameof(BlockShapeNew.rotationsToQuats));
            MethodInfo getRotation = typeof(BlockValue)
                .GetProperty(nameof(BlockValue.rotation)).GetGetMethod();
            MethodInfo addition = AccessTools.Method(typeof(Vector3), "op_Addition",
                new Type[] { typeof(Vector3), typeof(Vector3) });
            MethodInfo multiply = AccessTools.Method(typeof(Quaternion), "op_Multiply",
                new Type[] { typeof(Quaternion), typeof(Vector3) });
            int rotationIndex = -1, rotationMatches = 0;
            LocalVariableInfo rotationLocal = null;
            for (var i = 0; i + 4 < codes.Count; i++)
            {
                if (codes[i].opcode != OpCodes.Ldsfld || !Equals(codes[i].operand, rotations)) continue;
                if (codes[i + 1].opcode != OpCodes.Ldarga_S && codes[i + 1].opcode != OpCodes.Ldarga) continue;
                if (codes[i + 2].opcode != OpCodes.Call || !Equals(codes[i + 2].operand, getRotation)) continue;
                if (codes[i + 3].opcode != OpCodes.Ldelem || !Equals(codes[i + 3].operand, typeof(Quaternion))) continue;
                if (codes[i + 4].opcode != OpCodes.Stloc_S && codes[i + 4].opcode != OpCodes.Stloc) continue;
                if (!(codes[i + 4].operand is LocalVariableInfo local) || local.LocalType != typeof(Quaternion)) continue;
                rotationIndex = i + 5;
                rotationLocal = local;
                rotationMatches++;
            }
            int scaleIndex = -1, scaleMatches = 0;
            for (var i = 0; i + 3 < codes.Count; i++)
            {
                if (codes[i].opcode != OpCodes.Ldloc_S && codes[i].opcode != OpCodes.Ldloc) continue;
                if (!(codes[i].operand is LocalVariableInfo center) || center.LocalType != typeof(Vector3)) continue;
                if (codes[i + 1].opcode != OpCodes.Call || !Equals(codes[i + 1].operand, addition)) continue;
                if (codes[i + 2].opcode != OpCodes.Call || !Equals(codes[i + 2].operand, multiply)) continue;
                if (codes[i + 3].opcode != OpCodes.Ldloc_S && codes[i + 3].opcode != OpCodes.Ldloc) continue;
                if (!(codes[i + 3].operand is LocalVariableInfo offset) || offset.LocalType != typeof(Vector3)) continue;
                scaleIndex = i + 2;
                scaleMatches++;
            }
            if (rotationMatches != 1 || scaleMatches != 1 || scaleIndex < rotationIndex)
                throw new InvalidOperationException("Cannot patch BlockShapeNew.renderFace: expected one rotation " +
                    "and one subsequent scaling match, found " + rotationMatches + " rotation and " + scaleMatches + " scaling matches.");

            LocalBuilder scale = generator.DeclareLocal(typeof(Vector3));
            MethodInfo scaleMethod = AccessTools.Method(typeof(Vector3), "Scale",
                new Type[] { typeof(Vector3), typeof(Vector3) });
            // Scale the centered vertex before rotation, leaving world-space translation unchanged.
            var scaling = new CodeInstruction[] {
                new CodeInstruction(OpCodes.Ldloc, scale),
                new CodeInstruction(OpCodes.Call, scaleMethod)
            };
            scaling[0].labels.AddRange(codes[scaleIndex].labels);
            codes[scaleIndex].labels.Clear();
            codes.InsertRange(scaleIndex, scaling);

            MethodInfo method = AccessTools.Method(typeof(BlockShapeNew_renderFace), "DynamicRotation");
            var rotation = new CodeInstruction[] {
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_3),
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Ldloc, rotationLocal),
                new CodeInstruction(OpCodes.Ldloca, scale),
                new CodeInstruction(OpCodes.Call, method),
                new CodeInstruction(OpCodes.Stloc, rotationLocal)
            };
            rotation[0].labels.AddRange(codes[rotationIndex].labels);
            codes[rotationIndex].labels.Clear();
            codes.InsertRange(rotationIndex, rotation);
            Log.Out("[OcbCrookedDeco] Patched BlockShapeNew.renderFace rotation");
            Log.Out("[OcbCrookedDeco] Patched BlockShapeNew.renderFace scaling");
            return codes;
        }
    }

    [HarmonyPatch(typeof(NGuiWdwDebugPanels), nameof(NGuiWdwDebugPanels.showDebugPanel_FocusedBlock))]
    [HarmonyPatch(new Type[] { typeof(int), typeof(int), typeof(bool) })]
    public static class FocusedBlockDebugPatch
    {
        static void Postfix(NGuiWdwDebugPanels __instance, int x, int y, bool forceFocusedBlock,
            ref int __result)
        {
            EntityPlayerLocal player = __instance.playerEntity;
            if (player == null || player.inventory == null ||
                player.inventory.holdingItemData == null ||
                !player.HitInfo.bHitValid) return;
            WorldRayHitInfo hitInfo = player.HitInfo;
            Vector3i _blockPos = InputUtils.ShiftKeyPressed | forceFocusedBlock ? hitInfo.hit.blockPos : hitInfo.lastBlockPos;
            if (_blockPos.y < 0 || _blockPos.y >= 256) return;
            var world = GameManager.Instance.World;
            if (world == null) return;
            Chunk chunkFromWorldPos = (Chunk)world.GetChunkFromWorldPos(_blockPos);
            if (chunkFromWorldPos == null) return;
            int blockXz1 = World.toBlockXZ(_blockPos.x);
            int blockY = World.toBlockY(_blockPos.y);
            int blockXz2 = World.toBlockXZ(_blockPos.z);
            BlockValue bv = chunkFromWorldPos.GetBlock(blockXz1, blockY, blockXz2);
            GUI.Box(new Rect(x, __result, 260, 42), "");
            GUI.color = Color.yellow;
            GUI.Label(new Rect(x + 5, __result, 200f, 25f), "Crooked Deco");
            __result += 21;
            GUI.color = Color.white;
            // Check if we have a dynamic transform config
            if (bv.Block.Properties.Values.TryGetValue(
                "DynamicTransform", out string dynamicTransform))
            {
                Utils.DrawOutline(new Rect(x + 5, __result, 200f, 25f),
                    "Config: " + dynamicTransform.ToString(),
                    NGuiWdwDebugPanels.guiStyleDebug, Color.black, Color.white);
                __result += 16;
            }
            else
            {
                Utils.DrawOutline(new Rect(x + 5, __result, 200f, 25f),
                    "No crooked deco config", NGuiWdwDebugPanels.guiStyleDebug,
                    Color.black, Color.white);
                __result += 16;
            }
            __result += 10;

        }
    }

}
