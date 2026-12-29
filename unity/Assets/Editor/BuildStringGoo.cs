// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Batch mode:
//   Unity -batchmode -quit -projectPath <this> -executeMethod BuildStringGoo.Bundle -out <folder>
//   Unity -batchmode       -projectPath <this> -executeMethod BuildStringGoo.Look   -out <png>
public static class BuildStringGoo
{
    const string Dir = "Assets/StringGoo/";

    public static string Arg(string name)
    {
        var a = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++)
            if (a[i] == name) return a[i + 1];
        return null;
    }

    public static Shader Load(string n)
    {
        AssetDatabase.ImportAsset(Dir + n + ".shader", ImportAssetOptions.ForceUpdate);
        var s = AssetDatabase.LoadAssetAtPath<Shader>(Dir + n + ".shader");
        if (s == null || !s.isSupported)
            throw new System.Exception("shader " + n + " missing or has errors");
        return s;
    }

    /// <summary>0.11.0: the rain pictures: kept as they are (no compression), with mipmaps, clamped.</summary>
    public static void Atlas(string n)
    {
        var path = Dir + n;
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) throw new System.Exception("texture " + n + " missing");
        ti.textureType = TextureImporterType.Default;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.filterMode = FilterMode.Trilinear;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.sRGBTexture = true;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.SaveAndReimport();
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) == null) throw new System.Exception("texture " + n + " did not import");
    }

    /// <summary>0.25.0: the sea's foam: numbers, not colours, in two channels; it repeats.</summary>
    public static void Lace(string n)
    {
        var path = Dir + n;
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) throw new System.Exception("texture " + n + " missing");
        ti.textureType = TextureImporterType.Default;
        ti.sRGBTexture = false;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 8;
        var ps = ti.GetPlatformTextureSettings("Standalone");
        ps.overridden = true; ps.maxTextureSize = 1024; ps.format = TextureImporterFormat.BC5;
        ti.SetPlatformTextureSettings(ps);
        ti.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex == null) throw new System.Exception("texture " + n + " did not import");
        Debug.Log("STRINGGOO LOOK lace " + tex.format + " " + tex.width);
    }

    public static void Bundle()
    {
        AssetDatabase.Refresh();
        Load("GooField");
        Load("GooComposite");
        Load("GooPlace");
        Load("GooPuddle");
        Load("GooPuddleLate");
        Load("GooRainTrail");
        Load("GooRainSplash");
        Load("GooWetPatch");
        Load("GooBubble");
        Load("GooFill");
        Load("GooSea");
        Load("GooSeaLate");
        Load("GooSeaFoam");
        Lace("SeaFoam.png");
        Atlas("RainAtlas.png");
        string o = Arg("-out") ?? "Build";
        Directory.CreateDirectory(o);
        var b = new AssetBundleBuild
        {
            assetBundleName = "stringgoo.unity3d",
            assetNames = new[] { Dir + "GooField.shader", Dir + "GooComposite.shader", Dir + "GooPlace.shader", Dir + "GooPuddle.shader", Dir + "GooPuddleLate.shader", Dir + "GooRainTrail.shader", Dir + "GooRainSplash.shader", Dir + "GooWetPatch.shader", Dir + "GooBubble.shader", Dir + "GooFill.shader", Dir + "GooSea.shader", Dir + "GooSeaLate.shader", Dir + "GooSeaFoam.shader", Dir + "RainAtlas.png", Dir + "SeaFoam.png" },
        };
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
        var m = BuildPipeline.BuildAssetBundles(o, new[] { b }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
        if (m == null) throw new System.Exception("bundle build failed");
        Debug.Log("STRINGGOO BUNDLE OK");
    }
}
