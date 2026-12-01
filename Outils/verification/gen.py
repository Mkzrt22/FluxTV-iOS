#!/usr/bin/env python3
"""Génère des classes partielles depuis les .xaml (champs x:Name, InitializeComponent, contrôle des
gestionnaires d'événements et des chemins x:Bind) pour compiler le code UWP hors de Windows."""
import re, sys, glob, os
import xml.etree.ElementTree as ET
ROOT = sys.argv[1]
OUT = sys.argv[2]
XNS = "http://schemas.microsoft.com/winfx/2006/xaml"
PRES = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"
W = "Windows.UI.Xaml."
DEFAULT = {
 "Storyboard": W+"Media.Animation.Storyboard", "DoubleAnimation": W+"Media.Animation.DoubleAnimation",
 "ScaleTransform": W+"Media.ScaleTransform", "CompositeTransform": W+"Media.CompositeTransform",
 "TranslateTransform": W+"Media.TranslateTransform", "RotateTransform": W+"Media.RotateTransform",
 "PlaneProjection": W+"Media.PlaneProjection", "GradientStop": W+"Media.GradientStop",
 "ImageBrush": W+"Media.ImageBrush", "SolidColorBrush": W+"Media.SolidColorBrush",
 "LinearGradientBrush": W+"Media.LinearGradientBrush",
 "Path": W+"Shapes.Path", "Rectangle": W+"Shapes.Rectangle", "Ellipse": W+"Shapes.Ellipse",
 "VisualState": W+"VisualState", "VisualStateGroup": W+"VisualStateGroup", "Run": W+"Documents.Run",
 "Page": W+"Controls.Page", "UserControl": W+"Controls.UserControl", "Application": W+"Application",
 "ResourceDictionary": W+"ResourceDictionary",
}
def clr(tag, nsmap):
    m = re.match(r"\{(.*)\}(.*)", tag); ns, name = m.group(1), m.group(2)
    if ns == PRES: return DEFAULT.get(name, W+"Controls."+name)
    if ns.startswith("using:"): return ns[6:]+"."+name
    raise Exception("ns inconnu "+ns)
out = []
problems = []
for path in sorted(glob.glob(ROOT+"/App.xaml")+glob.glob(ROOT+"/Views/*.xaml")+glob.glob(ROOT+"/UI/*.xaml")):
    src = open(path, encoding="utf-8-sig").read()
    root = ET.fromstring(src.encode("utf-8"))
    cls = root.get("{%s}Class" % XNS)
    if not cls: continue
    ns, name = cls.rsplit(".", 1)
    base = clr(root.tag, None)
    lines = ["namespace %s {" % ns, "  partial class %s : global::%s {" % (name, base), "    void InitializeComponent() { }"]
    checks = []
    # Les noms à l'intérieur d'un modèle (ControlTemplate, DataTemplate…) ne deviennent pas des champs
    def walk(el, in_template):
        local = re.sub(r"\{.*\}", "", el.tag)
        n = el.get("{%s}Name" % XNS) or el.get("Name")
        if n and el is not root and not in_template:
            lines.append("    internal global::%s %s;" % (clr(el.tag, None), n))
        for k, v in el.attrib.items():
            if not k.startswith("{") and re.fullmatch(r"On[A-Z][A-Za-z0-9_]*", v or ""):
                checks.append("_ = nameof(%s);" % v)
        for c in el:
            walk(c, in_template or local.endswith("Template"))
    walk(root, False)
    # x:Bind dans les DataTemplate typés
    for el in root.iter():
        dt = el.get("{%s}DataType" % XNS)
        if not dt: continue
        p, t = dt.split(":")
        typ = {"ui": "FluxTV.UI", "local": "FluxTV.Views"}[p] + "." + t
        for sub in el.iter():
            for k, v in sub.attrib.items():
                for b in re.findall(r"\{x:Bind\s+(?:Path=)?([A-Za-z0-9_.]+)", v or ""):
                    checks.append("_ = ((global::%s)null).%s;" % (typ, b))
    lines.append("    void __Check() { %s }" % " ".join(checks))
    lines += ["  }", "}"]
    out.append("\n".join(lines))
open(OUT, "w").write("// généré par gen.py\n#pragma warning disable\n" + "\n".join(out) + "\n")
print("ok", len(out), "classes")
