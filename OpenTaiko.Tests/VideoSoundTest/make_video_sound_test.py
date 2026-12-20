#!/usr/bin/env python3
"""Makes "Video Sound Test", a song for checking a video's own sound by ear and eye.

The song opens with a 12 s cutscene whose sound is part of the video file:
  - every second a beep plays together with a white flash, so a beep before or after its
    flash means picture and sound have drifted apart;
  - 0-4 s the beep is on both sides, 4-8 s on the left only, 8-12 s on the right only;
  - the beeps never drop out, also not during a .NET garbage collection.
Then a short Easy chart plays to a click on every note.

Needs the ffmpeg command line (with libx264 and libvorbis) on PATH.

    python make_video_sound_test.py "<your OpenTaiko>/Songs/L2 Custom Charts"
"""
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

FONT = Path(__file__).resolve().parents[2] / "OpenTaiko" / "Lang" / "font.ttf"

VIDEO_SOUND = ("aevalsrc="
    "0.5*sin(2*PI*1000*t)*lt(mod(t\\,1)\\,0.1)*lt(t\\,8)|"
    "0.5*sin(2*PI*1000*t)*lt(mod(t\\,1)\\,0.1)*(lt(t\\,4)+gte(t\\,8))"
    ":s=48000:d=12")
# a click every beat (120 BPM), the chart's notes sit on these
SONG_SOUND = ("aevalsrc="
    "0.35*sin(2*PI*880*t)*exp(-60*mod(t\\,0.5))|0.35*sin(2*PI*880*t)*exp(-60*mod(t\\,0.5))"
    ":s=48000:d=34")

CHART = """TITLE:Video Sound Test
SUBTITLE:--the cutscene's beeps must stay with its flashes
BPM:120
WAVE:videosound.ogg
OFFSET:0
DEMOSTART:0
.CUTSCENE_INTRO:videosound.mp4,1

COURSE:Easy
LEVEL:1

#START
{measures}
#END
"""
MEASURES = ["1111,"] * 4 + ["2222,"] * 4 + ["1212,"] * 4 + ["1122,"] * 2 + ["1,", "0,"]


def text(name, body, **opts):
    opts = {"fontfile": "font.ttf", "textfile": name + ".txt", "borderw": 5, "bordercolor": "black", **opts}
    return body, "drawtext=" + ":".join(f"{k}={v}" for k, v in opts.items())


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    out = Path(sys.argv[1]) / "Video Sound Test"
    if shutil.which("ffmpeg") is None:
        sys.exit("ffmpeg is not on PATH")
    if out.exists():
        sys.exit(f"{out} exists already")

    items = [
        text("clock", "%{pts:hms}", fontsize=120, fontcolor="0xff8030", x="(w-tw)/2", y=200, borderw=6),
        text("both", "BOTH", expansion="none", enable="'lt(t,4)'", fontsize=90, fontcolor="white", x="(w-tw)/2", y=430),
        text("left", "<<  LEFT", expansion="none", enable="'between(t,4,8)'", fontsize=90, fontcolor="0x60c0ff", x=120, y=430),
        text("right", "RIGHT  >>", expansion="none", enable="'gte(t,8)'", fontsize=90, fontcolor="0xff6080", x="w-tw-120", y=430),
        text("note", "Video sound test - each beep with a flash", expansion="none", fontsize=40, fontcolor="0xcccccc", x="(w-tw)/2", y=600, borderw=0),
    ]
    flash = "drawbox=enable='lt(mod(t,1),0.1)':x=0:y=0:w=iw:h=ih:color=white:t=fill"

    with tempfile.TemporaryDirectory() as tmp:
        work = Path(tmp)
        # relative names keep drive letters and spaces out of the filter
        shutil.copyfile(FONT, work / "font.ttf")
        for (body, _), name in zip(items, ("clock", "both", "left", "right", "note")):
            (work / (name + ".txt")).write_text(body, encoding="utf-8")
        vf = ",".join([flash] + [f for _, f in items])

        def ffmpeg(*args):
            subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *args], cwd=work, check=True)

        ffmpeg("-f", "lavfi", "-i", "color=c=0x101830:s=1280x720:r=30:d=12", "-f", "lavfi", "-i", VIDEO_SOUND,
               "-vf", vf, "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-shortest",
               "videosound.mp4")
        ffmpeg("-f", "lavfi", "-i", SONG_SOUND, "-c:a", "libvorbis", "-q:a", "4", "videosound.ogg")

        out.mkdir(parents=True)
        shutil.copyfile(work / "videosound.mp4", out / "videosound.mp4")
        shutil.copyfile(work / "videosound.ogg", out / "videosound.ogg")
    with open(out / "videosound.tja", "w", encoding="utf-8-sig", newline="\r\n") as f:
        f.write(CHART.format(measures="\n".join(MEASURES)))
    print(f"made {out}")


if __name__ == "__main__":
    main()
