using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Newtonsoft.Json;
using UnityEditor;

public static class ParryRenameCompatibility
{
    public static string Apply()
    {
        var mapping = JsonConvert.DeserializeObject<Dictionary<string,string>>(File.ReadAllText("../BuildArtifacts/ParryRename/mapping.json"));
        mapping["block"] = "parry";
        var inverse = mapping.ToDictionary(x => x.Value, x => x.Key);
        int fields = 0;
        foreach (var file in Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            var tree = CSharpSyntaxTree.ParseText(source);
            var inserts = new List<KeyValuePair<int,string>>();
            foreach (var field in tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>())
            {
                if (field.Modifiers.Any(SyntaxKind.StaticKeyword) || field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || field.Modifiers.Any(SyntaxKind.ConstKeyword)) continue;
                var attributes = field.AttributeLists.ToFullString();
                if (attributes.Contains("NonSerialized")) continue;
                if (!field.Modifiers.Any(SyntaxKind.PublicKeyword) && !attributes.Contains("SerializeField")) continue;
                foreach (var variable in field.Declaration.Variables)
                {
                    if (!inverse.TryGetValue(variable.Identifier.ValueText, out var old)) continue;
                    if (attributes.Contains("FormerlySerializedAs(\"" + old + "\")")) continue;
                    if (field.Declaration.Variables.Count != 1) throw new Exception("Split serialized declaration first: " + file);
                    inserts.Add(new KeyValuePair<int,string>(field.SpanStart, "[UnityEngine.Serialization.FormerlySerializedAs(\"" + old + "\")]\n" + new string(' ', field.GetLocation().GetLineSpan().StartLinePosition.Character)));
                    fields++;
                }
            }
            foreach (var insert in inserts.OrderByDescending(x => x.Key)) source = source.Insert(insert.Key, insert.Value);
            if (inserts.Count > 0) File.WriteAllText(file, source);
        }
        AssetDatabase.Refresh();
        return "Added legacy field migration attributes: " + fields;
    }
}
