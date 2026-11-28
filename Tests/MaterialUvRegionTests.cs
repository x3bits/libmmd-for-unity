using System;
using UnityEngine;
class MaterialUvRegionTests
{
    static void Main()
    {
        // Texture alpha only counts where the material's triangles sample.
        var pixels = new Color32[4 * 4];
        for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255,255,255,255);
        pixels[3 * 4 + 3] = new Color32(255,255,255,0); // Transparent texel at the top-right corner.
        var uv = new[] {new UnityEngine.Vector2(0,0), new UnityEngine.Vector2(.25f,0), new UnityEngine.Vector2(0,.25f),
            new UnityEngine.Vector2(.5f,.5f), new UnityEngine.Vector2(1,.5f), new UnityEngine.Vector2(.5f,1)};
        var triangles = new[] {0,1,2, 3,4,5};
        if (new LibMMD.Unity3D.MaterialUvRegion(uv,triangles,0,3).HasTransparentTexel(pixels,4,4,253))
            throw new Exception("Opaque UV region reported transparent");
        if (!new LibMMD.Unity3D.MaterialUvRegion(uv,triangles,3,3).HasTransparentTexel(pixels,4,4,253))
            throw new Exception("Region bordering a transparent texel reported opaque");
        var wrapped = new[] {new UnityEngine.Vector2(-.25f,-.25f), new UnityEngine.Vector2(0,-.25f), new UnityEngine.Vector2(-.25f,0)};
        if (!new LibMMD.Unity3D.MaterialUvRegion(wrapped,new[] {0,1,2},0,3).HasTransparentTexel(pixels,4,4,253))
            throw new Exception("Repeated UVs must wrap to the transparent texel");
        Console.WriteLine("PASS: UV-region transparency, filtering border and wrapping" );
    }
}
