"""Prevent Project 144's natural-building template from breaking game creation."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET


class Project144Test(unittest.TestCase):
    def test_drill_tunnel_has_an_explicit_spawnable_building_type(self):
        defs = Path(__file__).resolve().parents[1] / "1.7" / "Defs"
        entries = ET.parse(defs / "Project144Raid.xml").getroot().findall("ThingDef")
        entries = {entry.findtext("defName"): entry for entry in entries}
        tunnel = entries["LastAutumn_Project144DrillTunnel"]
        self.assertEqual("BuildingNaturalBase", tunnel.get("ParentName"))
        self.assertEqual("Building", tunnel.findtext("thingClass"))
        self.assertEqual("true", tunnel.findtext("building/neverBuildable"))
