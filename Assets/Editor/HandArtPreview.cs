using System.IO;
using UnityEngine;

// Saves the pictures of the duels as PNG files, to check how they look
public static class HandArtPreview
{
    public static void Save()
    {
        Directory.CreateDirectory("Builds");
        for (int i = 0; i < 3; i++)
            File.WriteAllBytes($"Builds/hand{i}.png", HandArt.Make(i).texture.EncodeToPNG());
        File.WriteAllBytes("Builds/heart.png", HandArt.Heart().texture.EncodeToPNG());
        File.WriteAllBytes("Builds/ghost.png", HandArt.Ghost().texture.EncodeToPNG());
        File.WriteAllBytes("Builds/cage.png", HandArt.Cage().texture.EncodeToPNG());
        File.WriteAllBytes("Builds/map.png", HandArt.Map().texture.EncodeToPNG());
        File.WriteAllBytes("Builds/jar.png", HandArt.Jar().texture.EncodeToPNG());
        File.WriteAllBytes("Builds/vacuum.png", HandArt.Vacuum().texture.EncodeToPNG());
        File.WriteAllBytes("Builds/tap.png", HandArt.Tap().texture.EncodeToPNG());
    }
}
