# Spooner Systems - the scan panel's numbers, digit by digit.
#
# Tesseract mixes up the 0, 6 and 8 of the game's font (its 0 has a stroke). So each
# digit is told by weights learned from real panels at 3440 x 1440 (digits.npy): a
# 15 x 21 picture of it in the red and in the green light, kept apart because the
# cockpit's glass draws them a little apart. One more class is "no digit here", for
# what lies between two digits, the arrow beside a value, and the sky behind.
import os
import re

try:
    import numpy as np
except ImportError:  # without numpy the numbers are left to tesseract
    np = None

GW, GH, TALL = 15, 21, 19   # a picture's size, and a digit's height in it
CLASSES = "0123456789%_"    # _: no digit
WIDE = {"1": (10, 12), "%": (22, 24)}  # how wide each is drawn, others 14 to 16
_weights = None


def _load():
    global _weights
    if _weights is None:
        _weights = np.load(os.path.join(os.path.dirname(os.path.abspath(__file__)), "digits.npy")).astype(float)
    return _weights


def planes(im, box, height):
    # the red and the green light of a part of the picture, without what is behind
    # the text, sized so that its digits are as tall as the learned ones
    from PIL import Image, ImageChops, ImageFilter
    x0, y0, x1, y1 = (int(round(v)) for v in box)
    m, s, out = int(round(height * 1.8)), TALL / height, []
    for c in im.crop((x0 - m, y0 - m, x1 + m, y1 + m)).split()[:2]:
        v = ImageChops.subtract(c, c.filter(ImageFilter.BoxBlur(max(4, int(round(height * 1.28))))))
        v = v.crop((m, m, m + x1 - x0, m + y1 - y0))
        a = np.asarray(v.resize((max(1, int(v.width * s)), max(1, int(v.height * s))), Image.BICUBIC)).astype(float)
        out.append(a * 255 / max(40, a.max()))
    return out


def windows(P, cxs, cy):
    # the pictures round the middles cxs, one a line, as the weights take them
    out = []
    for a in P:
        p, y = np.pad(a, 24), int(round(cy - GH / 2)) + 24
        q = np.stack([p[y:y + GH, int(round(c - GW / 2)) + 24:int(round(c - GW / 2)) + 24 + GW].ravel() for c in cxs])
        q = q - q.mean(1, keepdims=True)
        out.append(q / (np.sqrt((q * q).sum(1, keepdims=True)) + 1e-6))
    return np.hstack(out + [np.ones((len(cxs), 1))])


def middle(P):
    # the row's height in the picture: the band with the most ink
    ink = (P[0] + P[1] > 150).sum(1).astype(float)
    return int(np.argmax(np.convolve(ink, np.ones(TALL), "same"))) + .5


def read(im, box, height):
    # the number in a part of the picture: (text, how sure its least sure digit is)
    if np is None:
        return "", 0.0
    P = planes(im, box, height)
    a = np.maximum(P[0], P[1])
    n = a.shape[1]
    if a.shape[0] < GH - 4 or n < 8 or (a > 75).sum() < 30:
        return "", 0.0
    cy = middle(P)
    on = (a[max(0, int(cy) - 10):int(cy) + 11] > 75).any(0)
    upper = a[max(0, int(cy) - 9):int(cy) + 2].max(0)
    halves = np.arange(0, 2 * n + 1) / 2.0
    W = _load()  # a pixel up and down too: the middle is not exact
    score = sum(windows(P, halves, cy + d) @ W for d in (-1, 0, 1)) / 3
    best = [(0.0, None)] + [(-1e9, None)] * n
    for x in range(n):
        here = best[x][0]
        if here <= -1e8:
            continue
        v = here - (.25 if on[x] else 0)  # ink left out costs
        if v > best[x + 1][0]:
            best[x + 1] = (v, (x, "", 9.0))
        if not on[x]:
            continue
        for w in (4, 5, 6, 7):            # the point: low, and small
            if x + w <= n and on[x:x + w].sum() >= 3 and upper[x:x + w].max() < 110:
                if best[x][1] and best[x][1][1] == ".":
                    break  # one point, however wide
                v = here + w * .5
                if v > best[x + w][0]:
                    best[x + w] = (v, (x, ".", 9.0))
        for w in (10, 12, 14, 15, 16, 22, 24):
            if x + w > n:
                continue
            s = score[2 * x + w]
            for i, ch in enumerate(CLASSES[:-1]):
                if w not in WIDE.get(ch, (14, 15, 16)):
                    continue
                k = s[i] - max(s[j] for j in range(len(CLASSES)) if j != i)
                v = here + (k - .1) * w
                if k > 0 and v > best[x + w][0]:
                    best[x + w] = (v, (x, ch, k))
    # from the right edge back to the first wide space: what is left of it is another
    # number (a module's +34%)
    text, sure, x, space = "", 9.0, n, 0
    while x > 0 and best[x][1]:
        x, ch, k = best[x][1]
        space = 0 if ch else space + 1
        if text and space > 9:
            break
        text, sure = ch + text, min(sure, k)
    return re.sub(r"\.+", ".", text).strip("."), 0.0 if sure == 9.0 else sure
