using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FluxTV.Tests
{
    /// <summary>Règles d'affichage vérifiées sur le XAML et le C# de l'app (elle ne se lance pas hors de Windows).</summary>
    public static partial class CoreTests
    {
        /// <summary>
        /// Textes lisibles à 3 m : 13 epx au moins. Restent en dessous les icônes (pas des textes) et, à 12, les petits titres en
        /// capitales grasses, l'heure dans les cases étroites du guide et la lettre des pastilles de la manette ; l'animation de
        /// lancement a ses propres tailles.
        /// </summary>
        public static void TestTextSizes()
        {
            const double min = 13;
            var smaller = new Dictionary<string, double> { ["EyebrowText"] = 12, ["GuideCellTime"] = 12 };
            var root = RepoRoot();
            var problems = new List<string>();
            var sizes = 0;
            static double Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : double.NaN;
            foreach (var file in AppFiles(root, "*.xaml"))
            {
                var name = Path.GetFileName(file);
                if (name == "IntroView.xaml") continue;
                XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
                foreach (var e in XDocument.Load(file, LoadOptions.SetLineInfo).Descendants())
                {
                    var where = name + ":" + ((System.Xml.IXmlLineInfo)e).LineNumber;
                    if (e.Name.LocalName == "Setter" && (string)e.Attribute("Property") == "FontSize")
                    {
                        sizes++;
                        var size = Number((string)e.Attribute("Value"));
                        var style = (string)e.Parent?.Attribute(x + "Key") ?? "?";
                        if (size < (smaller.TryGetValue(style, out var allowed) ? allowed : min)) problems.Add(where + " : style " + style + " à " + size);
                        continue;
                    }
                    if (!(e.Attribute("FontSize") is XAttribute a)) continue;
                    sizes++;
                    var icon = ((string)e.Attribute("Style") ?? "").Contains("IconText") || ((string)e.Attribute("FontFamily") ?? "").Contains("FontIcons");
                    if (!icon && Number(a.Value) < min) problems.Add(where + " : " + a.Value);
                }
            }
            foreach (var file in AppFiles(root, "*.cs"))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\bFontSize\s*=\s*([\d.]+)"))
                {
                    sizes++;
                    var name = Path.GetFileName(file);
                    if (Number(m.Groups[1].Value) < (name == "Hint.cs" ? 12 : min)) problems.Add(name + " : " + m.Value);
                }
            Assert.True(sizes > 100, "tailles relues : " + sizes);
            Assert.True(problems.Count == 0, "textes trop petits : " + string.Join(" ; ", problems));
        }
    }
}
