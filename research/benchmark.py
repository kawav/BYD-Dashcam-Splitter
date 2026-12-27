# /// script
# requires-python = ">=3.12"
# dependencies = ["av==19.1.0", "imageio-ffmpeg==0.8.2"]
# ///
"""Measure one BYD five-view file locally. All outputs are temporary."""

import argparse
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from time import perf_counter

import av
import imageio_ffmpeg


# Width, height, x, y in the original frame. Names are positional.
CROPS = (
    (1920, 1080, 0, 0),
    (800, 540, 1920, 0),
    (800, 540, 2720, 0),
    (800, 540, 1920, 540),
    (800, 540, 2720, 540),
)
FFMPEG = [imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-v", "error", "-xerror"]


def inspect_video(path, size):
    with av.open(str(path)) as container:
        if len(container.streams.video) != 1:
            raise ValueError("Expected one video stream")
        video = container.streams.video[0]
        dimensions = (video.cctx.width, video.cctx.height)
        if dimensions != size:
            raise ValueError(f"Expected {size}, got {dimensions}")
        pts = sorted(packet.pts * packet.time_base for packet in container.demux(video)
                     if packet.pts is not None)
        if not pts:
            raise ValueError("Missing video timestamps")
        return pts


def encode(args, outputs):
    filters = ["crop=" + ":".join(map(str, rect)) for rect in CROPS]
    indices = range(len(CROPS))
    graph = "[0:v:0]split=5" + "".join(f"[s{i}]" for i in indices)
    graph += "".join(f";[s{i}]{filters[i]}[v{i}]" for i in indices)
    value = str(args.quality)
    if args.encoder == "amf":
        encoder = ["-c:v", "h264_amf", "-quality", "speed", "-rc", "cqp",
                   "-qp_i", value, "-qp_p", value, "-qp_b", value, "-pix_fmt", "nv12"]
    else:
        encoder = ["-c:v", "libx264", "-preset", args.encoder, "-crf", value]
    base = FFMPEG + ["-n"]
    if args.seconds:
        base += ["-t", str(args.seconds)]
    base += ["-i", str(args.input.resolve())]
    for group in ([[i] for i in indices] if args.serial else [indices]):
        cmd = base.copy()
        if not args.serial:
            cmd += ["-filter_complex", graph]
        for i in group:
            if args.serial:
                cmd += ["-map", "0:v:0", "-vf", filters[i]]
            else:
                cmd += ["-map", f"[v{i}]"]
            # Silent samples only. Preserve the camera clock, including irregular intervals.
            cmd += ["-an", "-map_metadata", "-1", "-fps_mode", "passthrough",
                    "-enc_time_base", "demux", *encoder, str(outputs[i])]
        subprocess.run(cmd, check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("--encoder", choices=["amf", "veryfast", "medium"], default="veryfast")
    parser.add_argument("--quality", type=int, default=18, choices=range(1, 52),
                        metavar="1..51", help="AMF QP or x264 CRF (default: 18)")
    parser.add_argument("--seconds", type=int, help="Limit the input to the first N seconds")
    parser.add_argument("--serial", action="store_true", help="Run five separate jobs")
    args = parser.parse_args()
    if args.seconds is not None and args.seconds <= 0:
        parser.error("--seconds must be positive")
    reference = inspect_video(args.input, (3520, 1080))
    if args.seconds:
        reference = [pts for pts in reference if pts - reference[0] < args.seconds]
    with TemporaryDirectory(prefix="byd-bench-") as tmp:
        outputs = [Path(tmp) / f"{i}.mp4" for i in range(len(CROPS))]
        start = perf_counter()
        encode(args, outputs)
        elapsed = perf_counter() - start
        mb = sum(p.stat().st_size for p in outputs) / 1_000_000
        print(f"{args.encoder} quality={args.quality} serial={args.serial}  "
              f"{elapsed:.2f} s  {mb:.2f} MB", flush=True)
        for path, rect in zip(outputs, CROPS):
            if inspect_video(path, rect[:2]) != reference:
                raise ValueError(f"{path.name}: presentation timestamps differ")
            subprocess.run([*FFMPEG, "-i", str(path), "-f", "null", "-"], check=True)
        print(f"Verified five decodable videos and {len(reference)} timestamps per video")


if __name__ == "__main__":
    main()
