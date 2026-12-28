# /// script
# requires-python = ">=3.12"
# dependencies = ["av==19.1.0"]
# ///
"""Validate full-length outputs independently. Uses only local video files."""
import argparse
import json
from pathlib import Path
from statistics import mean

import av


FIVE = {
    "01_主画面.mp4": (1920, 1080, 0, 0),
    "02_左上.mp4": (800, 540, 1920, 0),
    "03_右上.mp4": (800, 540, 2720, 0),
    "04_左下.mp4": (800, 540, 1920, 540),
    "05_右下.mp4": (800, 540, 2720, 540),
}

QUAD = {
    "01_左上.mp4": (960, 540, 0, 0),
    "02_右上.mp4": (960, 540, 960, 0),
    "03_左下.mp4": (960, 540, 0, 540),
    "04_右下.mp4": (960, 540, 960, 540),
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sample(frame, rect):
    w, h, x, y = rect
    plane = frame.planes[0]
    data = memoryview(plane)
    return [data[row * plane.line_size + col]
            for row in range(y + 6, y + h, 12) for col in range(x + 6, x + w, 12)]


def verify(source, dest):
    with av.open(str(source)) as original:
        video = original.streams.video[0]
        size = (video.cctx.width, video.cctx.height)
        views = {(3520, 1080): FIVE, (1920, 1080): QUAD}.get(size)
        require(views, f"Wrong input dimensions {size}")
        require(set(p.name for p in dest.glob("*.mp4")) == set(views), f"Wrong outputs in {dest}")
        frame = next(original.decode(video))
        expected = {name: sample(frame, rect) for name, rect in views.items()}
    with av.open(str(source)) as original:
        times = sorted(p.pts * p.time_base for p in original.demux(video=0) if p.pts is not None)
        audio = any(s.codec_context and s.codec_context.channels for s in original.streams.audio)
    for name, (w, h, _, _) in views.items():
        with av.open(str(dest / name)) as c:
            stream = c.streams.video[0]
            require((stream.cctx.width, stream.cctx.height) == (w, h), f"{name}: dimensions")
            require(stream.cctx.name == "h264", f"{name}: codec")
            require(bool(c.streams.audio) == audio, f"{name}: audio mapping")
            stream.cctx.thread_type = "AUTO"
            decoded = []
            for frame in c.decode(stream):
                require(not frame.is_corrupt, f"{name}: corrupt frame")
                if not decoded:
                    actual = sample(frame, (w, h, 0, 0))
                    error = mean(abs(a-b) for a, b in zip(expected[name], actual))
                    require(error < 10, f"{name}: first-frame luma MAE {error:.2f}")
                decoded.append(frame.pts * frame.time_base)
            require(decoded == times, f"{name}: frame count or timestamps")
    print(f"PASS {source.name}: {len(views)} x {len(times)} frames", flush=True)
    return len(views), len(times) * len(views)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path, nargs="*")
    parser.add_argument("--manifest", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if args.manifest:
        args.input.extend(Path(p) for p in json.loads(args.manifest.read_text(encoding="utf-8-sig")))
    if not args.input:
        parser.error("provide source paths or a JSON manifest")
    used = set()
    count = frames = 0
    for path in args.input:
        stem = path.stem + "_split"
        folder = stem
        suffix = 1
        while folder.casefold() in used:
            suffix += 1
            folder = f"{stem} ({suffix})"
        used.add(folder.casefold())
        outputs, decoded = verify(path, args.output / folder)
        count += outputs
        frames += decoded
    require(len(list(args.output.iterdir())) == len(used), "Unexpected folders or partial results")
    print(f"PASS: {len(used)} recordings, {count} outputs, {frames} frames")
