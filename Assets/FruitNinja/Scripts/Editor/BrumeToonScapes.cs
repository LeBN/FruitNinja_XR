#if UNITY_EDITOR
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Branche la brume du projet (BrumeHauteur.hlsl) dans les shaders du pack ToonScapes. Le pack est sous licence
/// et n'est pas dans le dépôt : ses fichiers sont donc complétés sur place, une seule fois, sur chaque machine.
/// Deux lignes changent par shader. Pour revenir en arrière, réimporter le pack.
/// </summary>
public static class BrumeToonScapes
{
    const string Dossier = "Assets/ToonScapes/Shared Assets/Shaders", Inclusion = "#include \"Assets/FruitNinja/Shaders/BrumeHauteur.hlsl\"";

    [InitializeOnLoadMethod]
    static void AuDemarrage() => EditorApplication.delayCall += Brancher;

    [MenuItem("Fruity Ninja/Brancher la brume dans ToonScapes")]
    public static void Brancher()
    {
        if (!Directory.Exists(Dossier)) return;
        foreach (string chemin in Directory.GetFiles(Dossier, "*.shader"))
        {
            string s = File.ReadAllText(chemin);
            if (s.Contains(Inclusion)) continue;
            var melange = Regex.Match(s, @"(\w+)\.rgb = MixFog\(\1\.rgb, inputData\.fogCoord\);");
            string nouveau = melange.Success ? $"{melange.Groups[1].Value}.rgb = BrumeMixFog({melange.Groups[1].Value}.rgb, inputData.fogCoord, inputData.positionWS);" : null;
            if (!Regex.IsMatch(s, @"#define ASE_FOG\b"))
            {
                // Montagnes d'arrière-plan : brouillard d'Unity désactivé dans le shader, la brume est ajoutée à la couleur finale
                melange = Regex.Match(s, @"float3 Color = (\w+)\.rgb;");
                nouveau = melange.Success ? $"float3 Color = BrumeSeule({melange.Groups[1].Value}.rgb, PositionWS);" : null;
            }
            if (nouveau == null) continue;
            // Dernière inclusion d'URP de la même passe, avant le calcul du brouillard
            int passe = s.LastIndexOf("HLSLPROGRAM", melange.Index, System.StringComparison.Ordinal);
            const string Repere = "ShaderLibrary/ShaderGraphFunctions.hlsl\"";
            int i = passe < 0 ? -1 : s.IndexOf(Repere, passe, System.StringComparison.Ordinal);
            if (i < 0 || i > melange.Index) { Debug.LogWarning("[Brume] shader non reconnu : " + chemin); continue; }
            s = s.Remove(melange.Index, melange.Length).Insert(melange.Index, nouveau);
            s = s.Insert(i + Repere.Length, "\n\t\t\t" + Inclusion);
            File.WriteAllText(chemin, s);
            AssetDatabase.ImportAsset(chemin);
            Debug.Log("[Brume] branchée dans " + Path.GetFileName(chemin));
        }
    }
}
#endif
