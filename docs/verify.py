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


def sample(frame, rect, columns=72, rows=42):
    w, h, x, y = rect
    plane = frame.planes[0]
    data = memoryview(plane)
    xs = [x + (2*i+1)*w//(2*columns) for i in range(columns)]
    ys = [y + (2*i+1)*h//(2*rows) for i in range(rows)]
    return [data[row * plane.line_size + col] for row in ys for col in xs]


def compare(ref, actual, label):
    error = mean(abs(a-b) for a, b in zip(ref, actual, strict=True))
    require(error < 12, f"{label}: luma MAE {error:.2f}")


def geometry(rect, options):
    w, h, x, y = rect
    if w != 800:
        return (w, h), rect, (w, h, 0, 0), 0
    if not options.wide:
        bar = 40 if options.bar else 0
        return (800, 540 + bar), rect, (800, 540, 0, bar), bar
    bar = 96 if options.bar else 0
    if options.wide == "stretch":
        body = (1920, 1080-bar, 0, bar)
    elif options.wide == "fill":
        crop = 410 if bar else 450
        rect = (800, crop, x, y + ((540-crop)//4)*2)
        body = (1920, 1080-bar, 0, bar)
    else:
        body = (1440, 972, 240, 102) if bar else (1600, 1080, 160, 0)
    return (1920, 1080), rect, body, bar


def verify(source, dest, options):
    with av.open(str(source)) as original:
        times = sorted(p.pts * p.time_base for p in original.demux(video=0) if p.pts is not None)
        audio = any(s.codec_context and s.codec_context.channels for s in original.streams.audio)
        video = original.streams.video[0]
        size = video.cctx.width, video.cctx.height
        layout = {(3520, 1080): FIVE, (1920, 1080): QUAD}.get(size)
        require(layout and times, f"Wrong input or no frames {size}")
        selection = options.five if layout is FIVE else options.quad
        if selection == "none":
            return 0, 0
        numbers = range(1, len(layout)+1) if selection == "all" else set(map(int, selection.split(",")))
        views = {name: geometry(rect, options) for n, (name, rect) in enumerate(layout.items(), 1)
                 if n in numbers}
        require(views and len(views) == len(numbers), "Invalid selection")
        require({p.name for p in dest.iterdir()} == set(views), f"Wrong outputs in {dest}")
    # Retain a few frames far enough apart to include changes to the clock.
    checks = {0, min(50, len(times)//2), min(125, len(times)-1)}
    with av.open(str(source)) as original:
        original.streams.video[0].cctx.thread_type = "AUTO"
        refs = {}
        for i, frame in enumerate(original.decode(video=0)):
            if i in checks:
                refs[i] = frame
            if i == max(checks):
                break
        require(refs.keys() == checks, "Missing input frames")
    for name, ((w, h), rect, body, bar) in views.items():
        with av.open(str(dest / name)) as c:
            stream = c.streams.video[0]
            require((stream.cctx.width, stream.cctx.height) == (w, h), f"{name}: dimensions")
            require(stream.cctx.name == "h264", f"{name}: codec")
            require(stream.sample_aspect_ratio in (None, 1), f"{name}: non-square pixels")
            require(bool(c.streams.audio) == audio, f"{name}: audio mapping")
            stream.cctx.thread_type = "AUTO"
            decoded = []
            for frame in c.decode(stream):
                require(not frame.is_corrupt, f"{name}: corrupt frame")
                if len(decoded) in refs:
                    ref = refs[len(decoded)]
                    compare(sample(ref, rect), sample(frame, body), name)
                    if options.wide == "stretch" and rect[0] == 800:
                        # Sample all four edges independently to catch hidden crops and padding.
                        for edge in ("top", "bottom", "left", "right"):
                            def strip(region):
                                rw, rh, rx, ry = region
                                if edge in ("left", "right"):
                                    return rw//20, rh, rx + (0 if edge == "left" else rw-rw//20), ry
                                return rw, rh//20, rx, ry + (0 if edge == "top" else rh-rh//20)
                            compare(sample(ref, strip(rect)), sample(frame, strip(body)), name + edge)
                    if body[2]:
                        for x in (20, w-60):
                            require(mean(sample(frame, (40, body[1], x, body[3]))) < 24, "Padding")
                    if bar:
                        target = sample(ref, (1920, 96, 0, 0), 320, 24)
                        actual = sample(frame, (w, bar, 0, 0), 320, 24)
                        compare(target, actual, name + " bar")
                        if not decoded:
                            first = target
                        else:
                            changed = [i for i, (a, b) in enumerate(zip(first, target)) if abs(a-b) > 60]
                            if len(changed) >= 10:
                                now = sum(abs(actual[i]-target[i]) for i in changed)
                                frozen = sum(abs(actual[i]-first[i]) for i in changed)
                                require(now < frozen, name + ": stale status strip")
                decoded.append(frame.pts * frame.time_base)
            require(decoded == times, f"{name}: frame count or timestamps")
    print(f"PASS {size}: {len(views)} x {len(times)} frames", flush=True)
    return len(views), len(times) * len(views)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path, nargs="*")
    parser.add_argument("--five", default="all")
    parser.add_argument("--quad", default="all")
    parser.add_argument("--wide", choices=["fit", "stretch", "fill"])
    parser.add_argument("--bar", action="store_true")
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
        outputs, decoded = verify(path, args.output / folder, args)
        if outputs:
            used.add(folder.casefold())
        count += outputs
        frames += decoded
    require(len(list(args.output.iterdir())) == len(used), "Unexpected folders or partial results")
    print(f"PASS: {len(used)} recordings, {count} outputs, {frames} frames")
