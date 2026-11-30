"""Run against a disposable Linux publish directory with Wayland and XWayland."""

import argparse
import os
from pathlib import Path
import subprocess
import sys
import unittest


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("publish", type=Path, help="Disposable publish directory; startup can update its data files")
options = parser.parse_args()
publish = options.publish.resolve()


@unittest.skipUnless(sys.platform == "linux", "Requires Linux")
class LinuxGraphicsFallbackTests(unittest.TestCase):
    def run_graphics(self, driver, *arguments):
        environment = os.environ.copy()
        environment.pop("OPENTAIKO_SYSTEM_GLES", None)
        environment.pop("ANGLE_DEFAULT_PLATFORM", None)
        environment["SDL_VIDEODRIVER"] = driver
        result = subprocess.run(
            [str(publish / "OpenTaiko"), "--mode=checkgl", "-w", "sdl", *arguments],
            cwd=publish,
            env=environment,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            timeout=60,
        )
        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertIn("[checkgl] OK", result.stdout)
        log = (publish / "OpenTaiko.log").read_text(errors="replace")
        self.assertIn("SDL video driver: " + driver, log)
        return result.stdout

    @unittest.skipUnless(os.environ.get("WAYLAND_DISPLAY"), "Requires Wayland")
    def test_unavailable_angle_backend_falls_back_on_wayland(self):
        output = self.run_graphics("wayland", "-p", "d3d11")
        self.assertIn("Graphics fallback: system OpenGL ES", output)

    @unittest.skipUnless(os.environ.get("DISPLAY"), "Requires X11 or XWayland")
    def test_unavailable_angle_backend_respects_x11(self):
        output = self.run_graphics("x11", "-p", "d3d11")
        self.assertIn("Graphics fallback: system OpenGL ES", output)

    @unittest.skipUnless(os.environ.get("DISPLAY"), "Requires X11 or XWayland")
    def test_working_angle_opengl_is_not_replaced(self):
        output = self.run_graphics("x11", "-p", "opengl")
        self.assertNotIn("Graphics fallback:", output)
        self.assertIn("ANGLE", output)


if __name__ == "__main__":
    unittest.main(argv=[sys.argv[0]], verbosity=2)