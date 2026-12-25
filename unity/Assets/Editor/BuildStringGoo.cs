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
        Atlas("RainAtlas.png");
        string o = Arg("-out") ?? "Build";
        Directory.CreateDirectory(o);
        var b = new AssetBundleBuild
        {
            assetBundleName = "stringgoo.unity3d",
            assetNames = new[] { Dir + "GooField.shader", Dir + "GooComposite.shader", Dir + "GooPlace.shader", Dir + "GooPuddle.shader", Dir + "GooPuddleLate.shader", Dir + "GooRainTrail.shader", Dir + "GooRainSplash.shader", Dir + "GooWetPatch.shader", Dir + "GooBubble.shader", Dir + "RainAtlas.png" },
        };
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
        var m = BuildPipeline.BuildAssetBundles(o, new[] { b }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
        if (m == null) throw new System.Exception("bundle build failed");
        Debug.Log("STRINGGOO BUNDLE OK");
    }
}
