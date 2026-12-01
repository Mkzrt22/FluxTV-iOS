#!/usr/bin/env python3
"""Vérifie que chaque {StaticResource X} des .xaml existe (clé x:Key définie dans le projet), et que chaque
.xaml est bien formé. Les ressources système de Windows (préfixe System…) sont ignorées."""
import re, sys, glob
import xml.etree.ElementTree as ET
ROOT = sys.argv[1]
files = glob.glob(ROOT+"/App.xaml")+glob.glob(ROOT+"/Views/*.xaml")+glob.glob(ROOT+"/UI/*.xaml")
keys = set(); bad = 0
for f in files:
    src = open(f, encoding="utf-8-sig").read()
    try: ET.fromstring(src.encode("utf-8"))
    except ET.ParseError as e: print("XAML mal formé :", f, e); bad += 1
    keys |= set(re.findall(r'x:Key="([^"]+)"', src))
for f in files:
    src = open(f, encoding="utf-8-sig").read()
    for k in sorted(set(re.findall(r'\{StaticResource\s+([A-Za-z0-9_.]+)\}', src))):
        if k not in keys and not k.startswith("System"):
            print("Ressource introuvable :", f.replace(ROOT+"/", ""), k); bad += 1
print("ressources : %d problème(s)" % bad)
