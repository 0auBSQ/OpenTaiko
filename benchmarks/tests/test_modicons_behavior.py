from pathlib import Path
import shutil
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[2]


class ModIconsBehaviorTests(unittest.TestCase):
    def test_icon_selection_matches_original(self):
        lua = shutil.which("lua5.4")
        if lua is None:
            self.skipTest("lua5.4 is not installed")
        script = ROOT / "OpenTaiko" / "System" / "Open-World Memories" / "Modules" / "ROActivities" / "modicons" / "Script.lua"
        subprocess.run([lua, str(Path(__file__).with_name("modicons_behavior.lua")), str(script)], check=True)


if __name__ == "__main__":
    unittest.main()