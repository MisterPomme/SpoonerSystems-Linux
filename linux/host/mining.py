#!/usr/bin/env python3
# The mining scanner, Linux way (stands in for MiningScanner / RockReader /
# RefineryReader in src/SpoonerSystems.cs, which read with Windows.Media.Ocr).
#
# Same job: read the RS number off the scan screen, the rock's numbers off the
# SCAN RESULTS panel (MINING > BREAK), the lists under them (WHAT IT IS) and
# the refinery terminal's orders. Same rules where they matter: a number counts
# once it reads the same twice in a row, the rock's numbers must agree twice
# before the page hears of them, and the rock is "gone" after a short miss
# window. Same messages to the page (scan / rock / rock-gone / rock-lists /
# refinery), built by the host in spooner_host.py.
#
# What changes is how the picture is read:
#   - the host hands over the picture: the desktop's screen sharing for a native
#     Wayland game (screenshare.py), ImageMagick's import for an X11 one;
#   - OCR is tesseract, on light text turned dark, in the C#'s own regions, with
#     word positions (TSV) to find the panel's rows by their labels;
#   - eng.traineddata is bundled in linux/tessdata (TESSDATA_PREFIX is pointed
#     there when it is present); any other installed language is a fallback.
#
# Best-effort, and said so: the C# matches digits glyph by glyph and colours
# the resistance red/green; this reads them as text, so side is always 0,
# extraction mode is not read, and the refinery lines are parsed loosely.
# Nothing is saved and nothing leaves the PC: every picture is read in memory
# and dropped, like the Windows one.

import collections
import difflib
import io
import itertools
import os
import re
import subprocess
import threading
import time

import digits  # the game's own digits, same folder

HERE = os.path.dirname(os.path.abspath(__file__))
TESSDATA = os.path.join(os.path.dirname(HERE), "tessdata")

# the RS number, as the C# reads it: 1-3 digits, a point or comma, 3 digits
NUM_RE = re.compile(r"(?<![\d.,])(\d{1,3})[.,] ?(\d{3})(?![\d.,])")


def _env():
    env = dict(os.environ, OMP_THREAD_LIMIT="1")  # the game needs the cores more
    if os.path.exists(os.path.join(TESSDATA, "eng.traineddata")):
        env["TESSDATA_PREFIX"] = TESSDATA
    return env


def tesseract_lang():
    # eng if we have it (bundled or system), else the first language installed
    for d in (TESSDATA, "/usr/share/tessdata"):
        if os.path.exists(os.path.join(d, "eng.traineddata")):
            return "eng"
    try:
        for f in sorted(os.listdir("/usr/share/tessdata")):
            if f.endswith(".traineddata") and f != "osd.traineddata":
                return f[:-10]
    except OSError:
        pass
    return None


def grab_window(wid):
    # an X11 (XWayland) window as it is now, as a PIL image
    try:
        p = subprocess.run(["import", "-window", str(wid), "png:-"],
                           capture_output=True, timeout=10, env=_env())
    except Exception:
        return None
    if p.returncode or not p.stdout:
        return None
    from PIL import Image
    return Image.open(io.BytesIO(p.stdout)).convert("RGB")


def to_png(im):
    out = io.BytesIO()
    im.save(out, "PNG", compress_level=1)
    return out.getvalue()


def ink(im, box, by="max"):
    # a part of the picture, only its light text, on black. min: white text only
    # (every channel is high); max: coloured text too (a ship's own HUD); red, green:
    # that channel alone. The cockpit's glass draws the three a little apart, so one
    # alone is the sharpest: the strokes inside a 0 or an 8 stay open
    from PIL import ImageChops, ImageFilter
    tall = im.height
    im = im.crop(box)
    r, g, b = im.split()
    if by in ("red", "green"):
        v = r if by == "red" else g
    else:
        f = ImageChops.darker if by == "min" else ImageChops.lighter
        v = f(f(r, g), b)
    # what is behind the text goes away: only what is lighter than its surroundings stays
    return ImageChops.subtract(v, v.filter(ImageFilter.BoxBlur(max(6, tall // 90))))


def prepare(im, box, scale, by="min"):
    # the same, larger, and dark on light as tesseract likes it
    from PIL import Image, ImageOps
    v = ink(im, box, by)
    v = ImageOps.invert(v.point(lambda p: min(255, int(p * 2.2))))
    return v.resize((max(1, int(v.width * scale)), max(1, int(v.height * scale))), Image.BICUBIC)


def ocr(data, lang, whitelist=None, tsv=False, psm=None):
    cmd = ["tesseract", "stdin", "stdout", "-l", lang]
    if psm:
        cmd += ["--psm", str(psm)]
    if whitelist:
        cmd += ["-c", "tessedit_char_whitelist=" + whitelist]
    if tsv:
        cmd.append("tsv")  # a config file: after the options
    try:
        p = subprocess.run(cmd, input=data, capture_output=True, timeout=20, env=_env())
    except Exception:
        return ""
    return p.stdout.decode("utf-8", "replace")


def tsv_words(text):
    # tesseract's TSV: level, page, block, par, line, word, left, top, width, height, conf, text
    out = []
    for line in text.splitlines()[1:]:
        f = line.split("\t")
        if len(f) < 12 or f[0] != "5" or not f[11].strip():
            continue
        try:
            out.append((f[11].strip(), int(f[6]), int(f[7]), int(f[8]), int(f[9])))
        except ValueError:
            continue
    return out


def read_words(im, box, scale, lang, by="min"):
    # the words in a part of the picture: (text, x, y, w, h) in the picture's pixels
    png = to_png(prepare(im, box, scale, by))
    return [(t, box[0] + x / scale, box[1] + y / scale, w / scale, h / scale)
            for t, x, y, w, h in tsv_words(ocr(png, lang, tsv=True, psm=11))]


UNITS = ("M", "KM", "M/S", "SCU", "AUEC", "UEC", "KG", "S")


def find_number(words):
    # the RS number among the words: 3,170 on its own, not a distance or a price
    for t, x, y, w, h in words:
        m = NUM_RE.search(t)
        if not m or "%" in t or sum(c.isalpha() for c in t) > 1:
            continue
        if any(u.upper().strip(".,") in UNITS and abs((uy + uh / 2) - (y + h / 2)) < h * .6
               and 0 <= ux - (x + w) < h * 2 for u, ux, uy, _uw, uh in words):
            continue
        v = int(m.group(1) + m.group(2))
        if v >= 1000:
            return v, (x, y, w, h)
    return None


def _letters(t):
    return "".join(c for c in t.upper() if "A" <= c <= "Z")


def _like(t, *wants, at=.72):
    return any(difflib.SequenceMatcher(None, _letters(t), w).ratio() >= at for w in wants)


def _mid(w):
    return w[2] + w[4] / 2


def find_panel(words):
    # the results panel by its rows: MASS, RES(ISTANCE) and INST(ABILITY) under one
    # another on one left edge (two are enough, as in the C#'s Read5). Gives each
    # row's middle and where its label ends, the letter height and the row distance.
    names = (("MASS",), ("RES", "RESISTANCE"), ("INST", "INSTABILITY"))
    found = [[w for w in words if _like(w[0], *n)] for n in names]
    best = None
    for i in range(3):
        for j in range(i + 1, 3):
            for a in found[i]:
                for b in found[j]:
                    H = (a[4] + b[4]) / 2
                    d = (_mid(b) - _mid(a)) / (j - i)
                    if H < 5 or abs(a[1] - b[1]) > H * 2 or not H * 1.2 < d < H * 4.5:
                        continue
                    lx = min(a[1], b[1])
                    rows = []
                    for k, chars in enumerate((3.9, 3.0, 3.3)):
                        y = _mid(a) + (k - i) * d
                        own = [w for w in found[k] if abs(_mid(w) - y) < d * .4 and abs(w[1] - lx) < H * 2]
                        rows.append((y, own[0][1] + own[0][3] if own else lx + H * chars))
                    n = sum(1 for k in range(3) for w in found[k] if abs(_mid(w) - rows[k][0]) < d * .4)
                    if best is None or n > best[0]:
                        best = (n, {"lx": lx, "h": H, "d": d, "rows": rows})
    return best[1] if best else None


def _groups(line, gap):
    # the words of one line, left to right, parted where the space is wide
    out = []
    for w in sorted(line, key=lambda w: w[1]):
        if out and w[1] - (out[-1][-1][1] + out[-1][-1][3]) <= gap:
            out[-1].append(w)
        else:
            out.append([w])
    return out


def panel_edge(words, panel):
    # the right edge the values end on: 4.52 SCU under the numbers ends on it, and
    # never has the small arrow that can stand past MASS, RES or INST; else None
    H, d, y = panel["h"], panel["d"], panel["rows"][2][0]
    for w in words:
        if _letters(w[0]) == "SCU" and y + d * .5 < _mid(w) < y + d * 4 \
                and panel["lx"] + H * 8 < w[1] < panel["lx"] + H * 24:
            return w[1] + w[3]
    ends = []
    for row in (0, 1, 2):
        y, end = panel["rows"][row]
        ends += [w[1] + w[3] for w in words if abs(_mid(w) - y) < d * .4 and w[1] > end
                 and w[1] < panel["lx"] + H * 24 and re.search(r"\d\d\d$|\d%$|[.,]\d\d$", w[0])]
    return sorted(ends)[len(ends) // 2] if ends else None


NUMBERS = {"mass": r"[1-9]\d{0,6}", "res": r"(?:100|\d{1,2})%", "inst": r"\d{1,4}\.\d\d",
           "pc": r"\d{1,3}\.\d\d%?", "q": r"0|\d{3}|1000", "scu": r"\d{1,4}\.\d\d"}


def panel_cells(panel):
    # where MASS, RES and INST have their numbers: name -> box
    H, right = panel["h"], panel["right"]
    out = {}
    for row, (name, wide) in enumerate((("mass", 7), ("res", 3.7), ("inst", 6))):
        y, end = panel["rows"][row]
        out[name] = (max(end + 2, right - H * wide), y - H * .85, right + H * .2, y + H * .85)
    return out


def cell_votes(pictures, cells, height):
    # each cell's number in each picture (the HUD moves a little, so each is a new
    # look): name -> {text: weight}, the surer a reading the heavier
    out = {}
    for name, box in cells.items():
        votes = out[name] = collections.Counter()
        for im in pictures:
            text, sure = digits.read(im, box, height)
            if re.fullmatch(NUMBERS[name], text):
                votes[text] += .3 + min(sure, .7)
    return out


def leader(votes, by=1.5):
    # what most votes say, or None when none leads clearly
    top = votes.most_common(2) if votes else []
    return top[0][0] if top and (len(top) == 1 or top[0][1] > top[1][1] * by) else None


def read_cells(pictures, cells, height):
    return {k: leader(v) for k, v in cell_votes(pictures, cells, height).items()}


def panel_name(words, panel):
    # the rock's name: the letters one or two rows over MASS, under the title
    y0, H, d = panel["rows"][0][0], panel["h"], panel["d"]
    near = [w for w in words if y0 - d * 3.5 < _mid(w) < y0 - d * .5 and len(_letters(w[0])) >= 2
            and panel["lx"] - H * 2 < w[1] < panel["lx"] + H * 20]
    near = [w for w in near if not _like(w[0], "SCAN", "RESULTS", at=.8)]
    if not near:
        return ""
    y = max(_mid(w) for w in near)
    return "".join(_letters(w[0]) for w in sorted(near, key=lambda w: w[1]) if abs(_mid(w) - y) < d * .4)[:24]


def _add_up(nums, total):
    # the numbers when they make the total (to the rounding), else None. The game's
    # zero has a stroke and reads as an 8 at times: an 8 may be a 0 when one way,
    # and only one, makes the sum right
    # one that could not be read ("?", the last row under LOCK TARG AUTO) is the rest,
    # when it alone is missing
    if nums.count("?") == 1:
        rest = total - sum(float(n) for n in nums if n != "?")
        return [n if n != "?" else "?" for n in nums] if .06 < rest < total else None
    if "?" in nums:
        return None

    def ok(ns):
        return abs(sum(float(n) for n in ns) - total) < .0551
    if ok(nums):
        return nums
    text = "|".join(nums)
    at = [i for i, c in enumerate(text) if c == "8"]
    if len(at) > 8:
        return None
    for n in range(1, len(at) + 1):  # the fewest changes first
        good = set()
        for some in itertools.combinations(at, n):
            t = "".join("0" if i in some else c for i, c in enumerate(text)).split("|")
            if ok(t):
                good.add(tuple(t))
        if good:
            return list(good.pop()) if len(good) == 1 else None
    return None


def _quality(w):
    # 0, 325, 1000 as the list writes a quality, else None ($ and S are its 5)
    t = w[0].strip(".,-_ ").replace("$", "5").replace("S", "5").replace("O", "0")
    return t if re.fullmatch(r"0|\d{3}|1000", t) else None


def _rows(words, panel, head, until, pictures):
    # the lines under a list's head: (number, name, quality), 5 at most
    lx, H, d = panel["lx"], panel["h"], panel["d"]
    left = min(lx, head[1]) if abs(head[1] - lx) < H * 4 else head[1]
    near = [w for w in words if left - H < w[1] < left + H * 24 and _mid(head) + d * .4 < _mid(w) < until]
    lines = []
    for w in sorted(near, key=_mid):
        if lines and abs(_mid(lines[-1][0]) - _mid(w)) < d * .35:
            lines[-1].append(w)
        else:
            lines.append([w])
    out, last = [], None
    for line in lines:
        line.sort(key=lambda w: w[1])
        m = re.match(r"\D{0,1}(\d{1,4}\.\d\d)", line[0][0]) if line[0][1] < left + H * 3 else None
        rest = [w for w in line[1:] if w[1] > line[0][1] + H * 2]
        q = next((v for v in (_quality(w) for w in reversed(rest)) if v), None)
        name = "".join(_letters(w[0]) for w in rest if len(_letters(w[0])) > 1)
        name = re.sub(r"^(SCU|SC|CU)", "", name)
        if re.match(r"I?NERT", name):
            name = "INERTMATERIALS"  # LOCK TARG AUTO can be drawn over it
        elif re.search(r"LOCK|TARG|AUTO", name):
            continue
        if len(name) < 3 or line[0][1] > left + H * 3:
            continue
        if pictures and digits.np is not None:
            # its numbers again by the game's digits: tesseract mixes 0, 6 and 8 up
            y = sorted(_mid(w) for w in line)[len(line) // 2]
            end = line[0][1] + line[0][3]
            if any(_letters(w[0]).startswith("SC") for w in line[:1]):
                end = line[0][1] + H * 3.3  # 24.84 SCU read as one word
            got = read_cells(pictures, {
                "pc": (line[0][1] - 3, y - H * .85, min(end + 3, left + H * 5), y + H * .85),
                "q": (panel["right"] - H * 3.1, y - H * .85, panel["right"] + H * .2, y + H * .85)}, H * .95)
            m, q = re.match(r"(\d+\.\d\d)", got["pc"] or "") or m, got["q"] or q
        if last is not None and _mid(line[0]) - last > d * 1.6:
            break
        last = _mid(line[0])
        out.append((m.group(1) if m else "?", name[:24], q or "?"))
        if len(out) == 5:
            break
    return out


def panel_lists(words, panel, pictures=()):
    # COMP. 4.52 SCU and its rows (3.30% IRON (ORE) 521), CARGO 27.44 / 32.00 SCU and
    # its rows (20.73 SCU IRON (ORE) 325), in the shapes the page reads: comp
    # "3.30,IRONORE,521|..." and cargo "IRONORE,325,20.73|...". Rows count only when
    # they add up: to 100 %, to what the hold has
    d, H = panel["d"], panel["h"]
    out = {"scu": "", "used": "", "cap": "", "comp": [], "cargo": []}

    def line(head):
        return " ".join(w[0] for w in sorted(words, key=lambda w: w[1])
                        if abs(_mid(w) - _mid(head)) < d * .4 and head[1] < w[1] < head[1] + H * 24)

    under = [w for w in words if _mid(w) > panel["rows"][0][0] - d * 2]
    comp = next((w for w in under if _like(w[0], "COMP", "COMPOSITION")), None)
    hold = next((w for w in under if _like(w[0], "CARGO", "FULL")
                 and re.search(r"\d\.\d\d.*\d\.\d\d", line(w))), None)
    if comp:
        m = re.search(r"(\d+\.\d\d)", line(comp).replace(",", "."))
        out["scu"] = m.group(1) if m else ""
        scu = next((w for w in words if _letters(w[0]) == "SCU" and abs(_mid(w) - _mid(comp)) < d * .4), None)
        if scu and pictures and digits.np is not None:
            y = _mid(scu)
            got = read_cells(pictures, {"scu": (scu[1] - H * 5, y - H * .85, scu[1] - H * .15, y + H * .85)}, H * .95)
            out["scu"] = got["scu"] or out["scu"]
        below = _mid(hold) - d * .4 if hold and _mid(hold) > _mid(comp) else _mid(comp) + d * 6
        out["comp"] = _rows(words, panel, comp, below, pictures)
    if hold:
        m = re.search(r"(\d+\.\d\d)\D+(\d+\.\d\d)", line(hold))
        if float(m.group(1)) <= float(m.group(2)):
            out["used"], out["cap"] = m.group(1), m.group(2)
        out["cargo"] = _rows(words, panel, hold, 1e9, pictures)
    return out if comp or hold else None


def signatures():
    # the scan numbers there are: the page's own list (mining_data.js), times 1 to 30
    # rocks; None when it can't be read
    try:
        with open(os.path.join(HERE, "..", "..", "app", "app-js", "mining_data.js"), encoding="utf-8") as f:
            base = {int(n) for n in re.findall(r"\brs:(\d{4})\b", f.read())}
    except OSError:
        return None
    return {n * k for n in base for k in range(1, 31)} if len(base) > 10 else None


def hue_of(colour):
    # "#1e90ff" -> its hue in degrees, None for no colour or a grey
    import colorsys
    m = re.fullmatch(r"#?([0-9a-fA-F]{6})", str(colour or ""))
    if not m:
        return None
    hue, sat, _v = colorsys.rgb_to_hsv(*(int(m.group(1)[i:i + 2], 16) / 255 for i in (0, 2, 4)))
    return hue * 360 if sat > .25 else None


def has_pin(im, box, hue=None):
    # the scan's own sign: its pin just left of the number (or read into it), orange or in the colour of
    # the ship's maker (hue in degrees, the page says it), as the C#'s Pin
    import colorsys
    x, y, w, h = box
    h = max(6, h)
    c = im.crop((max(0, int(x - 2 * h)), max(0, int(y - h / 2)), max(1, int(x + h * 1.2)), int(y + h * 1.5)))
    n = 0
    for r, g, b in c.getdata():
        if r > 170 and 90 < g < 215 and b < 110 and r - b > 100:
            n += 1
        elif hue is not None and max(r, g, b) > 150 and max(r, g, b) - min(r, g, b) > 70:
            off = abs(colorsys.rgb_to_hsv(r / 255, g / 255, b / 255)[0] * 360 - hue) % 360
            n += min(off, 360 - off) < 15
    return n >= 6


class MiningScanner:
    # Enabled: MINING > AUTO-READ. Wanted: the page says you're scanning (MINING
    # tab open). RefWanted: the page says you're on foot at a refinery. The
    # callbacks are set by the host (spooner_host.py) and forward to the page.
    def __init__(self, in_front, grab, log=None):
        self.in_front = in_front  # () -> is the game the window in front
        self.grab = grab          # () -> (PIL image or None, why not)
        self.log = log or (lambda s: None)
        self.Enabled = False
        self.Wanted = False
        self.RefWanted = False
        self.PinHue = None        # the ship maker's colour, for the scan's pin
        self.Why = "starting"
        self.on_scan = None    # (value, rock_up)
        self.on_rock = None    # (dict: mass, res, inst, side, name, extract)
        self.on_gone = None    # ()
        self.on_lists = None   # (dict: scu, comp, used, cap, cargo, mass)
        self.on_ref = None     # (dict: place, orders[{no, time, rows}], why)
        self._th = None
        self._lang = tesseract_lang() or "eng"
        # RS number: the same twice in a row counts (C# candCount)
        self._candidate = None
        self._cand_count = 0
        # the rock panel
        self._box = None       # where the number was last read
        self._box_miss = 0
        self._by = "red"       # which way of reading found the panel
        self._num_by = "max"   # which way of reading the number worked last
        self._looks = 0
        self._at = None        # where the panel was last read
        self._said = ""
        self._whys = set()
        self._odd = set()
        self._known = signatures()
        self._votes = {}
        self._seen = {}        # what was read of the rock in view: MASS, RES, INST
        self._other = None     # another mass, read once
        self._looked = 0
        self._rock_miss = 0
        self._rock_held = False
        self._rock_sent = ""
        self._last_list = ""
        # the refinery terminal
        self._ref_open = False
        self._ref_miss = 0
        self._ref_sent = ""

    def start(self):
        if self._th is not None:
            return
        self._th = threading.Thread(target=self._run, name="mining scanner", daemon=True)
        self._th.start()

    def _run(self):
        lang = tesseract_lang()
        if lang is None:
            self.Why = "tesseract missing"
            self.log("mining scanner: tesseract is not installed, or has no language")
            return
        self._lang = lang
        while True:
            try:
                self._step()
            except Exception as e:
                self.log("mining scanner: %s" % e)
                time.sleep(2)

    # ---- one look -----------------------------------------------------------
    def _step(self):
        if not self.Enabled or not (self.Wanted or self.RefWanted):
            return self._idle("not scanning" if self.Enabled else "off")
        if not self.in_front():
            return self._idle("the game isn't in front")
        im, why = self.grab()
        if im is None:
            return self._idle("no picture of the game: " + why)
        self._say("reading")
        if self.RefWanted:
            self._ref_step(im)
        if self.Wanted:
            self._looks += 1
            self._scan_step(im)
            self._rock_step(im)
            time.sleep(0.1)
        else:
            self._gone("not scanning")
            time.sleep(1.0)

    def _say(self, why):
        # the reason in the log, once each time it changes
        self.Why = why
        if why != self._said:
            self._said = why
            self.log("mining scanner: " + why)

    def _idle(self, why):
        self._say(why)
        self._candidate, self._cand_count, self._box, self._at = None, 0, None, None
        if not (self.Enabled and self.Wanted):
            self._gone(why)
        time.sleep(0.4)

    def _gone(self, why):
        if not self._rock_held:
            return
        self._rock_held = False
        self._seen = {}
        self._rock_sent = ""
        self.log("mining scanner: the rock's details are gone (%s)" % why)
        if self.on_gone:
            self.on_gone()

    def _way(self):
        # the red light is the sharpest; the others while nothing is found (a blue HUD)
        if self._at is None:
            self._by = ("max", "red", "red", "green")[self._looks % 4]
        return self._by

    # ---- the RS number ------------------------------------------------------
    def _scan_step(self, im):
        W, H = im.size
        if self._box:
            x, y, w, h = self._box
            hit = find_number(read_words(im, (max(0, int(x - 8 * h)), max(0, int(y - 5 * h)),
                                              min(W, int(x + w + 8 * h)), min(H, int(y + 6 * h))),
                                         max(1.0, 4320 / H), self._lang, self._num_by))
        else:
            self._num_by = "max" if self._num_by == "red" else "red"  # each way in turn
            # the middle of the screen, where the scan puts it (C# Middle)
            hit = find_number(read_words(im, (W * 3 // 10, H * 15 // 100, W * 7 // 10, H * 75 // 100),
                                         max(1.0, min(2.5, 2880 / H)), self._lang, self._num_by))
        if hit is None:
            self._box_miss += 1
            if self._box_miss >= 4:
                self._box, self._candidate, self._cand_count = None, None, 0
            return
        v, box = hit
        if self._at and self._at[0] < box[0] < self._at[2] and self._at[1] < box[1] < self._at[3]:
            return  # a number of the results panel, not the scan's
        if (self._known is not None and v not in self._known) or not has_pin(im, box, self.PinHue):
            if v not in self._odd and len(self._odd) < 40:
                self._odd.add(v)
                self.log("mining scanner: %d is no scan number (%s)" % (
                    v, "not one there is" if self._known is not None and v not in self._known else "no pin beside it"))
            return
        self._box = box
        self._box_miss = 0
        if v == self._candidate:
            self._cand_count += 1
        else:
            self._candidate, self._cand_count = v, 1
        if self._cand_count == 2:
            self.log("mining scanner: scan number %d" % v)
        if self._cand_count >= 2 and self.on_scan:
            self.on_scan(v, self._rock_held)

    # ---- the SCAN RESULTS panel ---------------------------------------------
    def _rock_step(self, im):
        W, H = im.size
        by = self._way()
        # round where it was, else the right half of the screen (the C#'s region)
        box = self._at or (W * 45 // 100, H * 12 // 100, W, H * 88 // 100)
        # two sizes in turn: a word one of them drops, the other mostly has
        big = max(1.0, min(3.0, 2880 / H)) * (1.25 if self._at and self._looks % 2 else 1)
        words = read_words(im, box, big, self._lang, by)
        panel = find_panel(words)
        mass = res = inst = None
        pictures, got = [im], {}
        if panel:
            panel["right"] = panel_edge(words, panel)
            panel["why"] = "the values' edge was not found"
        if panel and panel["right"] and digits.np is None:
            panel["why"] = "numpy is missing (python-numpy): the numbers can't be read"
        elif panel and panel["right"]:
            # some more pictures, and what most of them say
            for _ in range(4):
                time.sleep(0.2)
                more, _why = self.grab()
                if more is not None and more.size == im.size:
                    pictures.append(more)
            got = cell_votes(pictures, panel_cells(panel), panel["h"] * .95)
            lead = {k: leader(v) for k, v in got.items()}
            panel["why"] = "MASS %s, RES %s, INST %s" % (lead["mass"], lead["res"], lead["inst"])
            if lead["res"] == "0%" and lead["inst"] in (None, "0.00"):
                got = {}  # the panel before its numbers are in
        if not any(got.values()):
            # what was seen, in the log: each new reason once, a few at most
            why = panel.get("why", "") if panel else "no MASS / RES / INST rows on the screen"
            if why not in self._whys and len(self._whys) < 40:
                self._whys.add(why)
                self.log("mining scanner: no rock: " + why)
            self._rock_miss += 1
            if self._rock_miss >= 3:
                self._at = None
            if self._rock_miss >= 6:
                self._seen = {}
                self._gone("not on screen")
            return
        self._rock_miss = 0
        lx, h, d, y0 = panel["lx"], panel["h"], panel["d"], panel["rows"][0][0]
        self._at = (max(0, int(lx - h * 4)), max(0, int(y0 - d * 5)),
                    min(W, int(lx + h * 52)), min(H, int(y0 + d * 20)))
        # another mass, twice in a row: another rock. Once: a look to leave out
        now, was = lead["mass"], leader(self._seen.get("mass"), 1.2)
        if was and now and now != was:
            if self._other != now:
                self._other = now
                return
            self._seen = {}
        self._other = None
        if not self._seen:
            self._votes, self._last_list, self._looked = {}, "", 0
        # what was read of this rock so far, the newest looks the heaviest
        self._looked += 1
        for k in ("mass", "res", "inst"):
            old = self._seen.setdefault(k, collections.Counter())
            for t in old:
                old[t] *= .8
            old.update(got[k])
        best = {k: leader(self._seen[k], 1.3) for k in self._seen}
        if self._looked < 2 or not best["mass"] or not best["res"]:
            return
        mass, res = int(best["mass"]), int(best["res"].rstrip("%"))
        inst = float(best["inst"]) if best["inst"] else -1.0
        self._rock_held = True
        now = "%d|%d|%.2f" % (mass, res, inst)
        if now != self._rock_sent and self.on_rock:
            self._rock_sent = now
            self.log("mining scanner: rock: mass %d, resistance %d%%, instability %s" % (
                mass, res, "%.2f" % inst if inst >= 0 else "not read yet"))
            self.on_rock({"mass": mass, "res": res, "inst": inst, "side": 0,
                          "name": panel_name(words, panel), "extract": False})
        lists = self._vote(panel_lists(words, panel, pictures))
        if lists and (lists["comp"] or lists["used"]) and self.on_lists:
            key = "%d|%s" % (mass, "|".join(lists.values()))
            if key != self._last_list:
                self._last_list = key
                self.log("mining scanner: rock %s SCU: %s; hold %s / %s: %s" % (
                    lists["scu"], lists["comp"] or "-", lists["used"] or "-", lists["cap"] or "-", lists["cargo"] or "-"))
                self.on_lists(lists, mass)

    def _vote(self, look):
        # the lists as most looks at this rock had them, cell by cell. The rows must add
        # up (to 100 %, to what is in the hold); a rock's that do not after some looks go
        # as they are: the page then says to check them against the game
        if look is None:
            return None
        v = self._votes

        def say(key, text):
            if text and text != "?":
                v.setdefault(key, collections.Counter())[text] += 1

        def top(key):
            return v[key].most_common(1)[0][0] if v.get(key) else "?"

        for k in ("scu", "used", "cap"):
            say(k, look[k])
        out = {"scu": top("scu"), "comp": "", "used": top("used").strip("?"), "cap": top("cap").strip("?"), "cargo": ""}
        for part, total in (("comp", 100.0), ("cargo", float(out["used"] or 0))):
            rows = look[part]
            if rows:
                say(part, str(len(rows)))
            for i, row in enumerate(rows):
                for j in (0, 1, 2):
                    say((part, len(rows), i, j), row[j])
            n = int(top(part)) if top(part) != "?" else 0
            if not n or v[part][str(n)] < 2:
                continue
            best = [[top((part, n, i, j)) for j in (0, 1, 2)] for i in range(n)]
            good = _add_up([c[0] for c in best], total)
            if good is None and part == "comp" and v[part][str(n)] >= 3:
                # the inert row is faint, and can lie under LOCK TARG AUTO: it is the rest
                good = _add_up(["?" if c[1] == "INERTMATERIALS" else c[0] for c in best], total)
            if good is None and part == "comp" and v[part][str(n)] >= 4 and [c[0] for c in best].count("?") < 2:
                good = [c[0] for c in best]
            if good:
                out[part] = "|".join(("%s,%s,%s" % (g, c[1], c[2])) if part == "comp" else
                                     ("%s,%s,%s" % (c[1], c[2], g)) for g, c in zip(good, best))
        return out

    # ---- the refinery terminal ----------------------------------------------
    def _ref_step(self, im):
        # the title sits in the top middle of the screen (C# TitleArea)
        w, h = im.size
        text = ocr(to_png(im.crop((w // 4, 0, w * 3 // 4, max(1, h * 36 // 100)))), self._lang, whitelist="ABCDEFGHIJKLMNOPQRSTUVWXYZ ")
        open_now = "REFIN" in text.upper().replace(" ", "")
        if not self._ref_open:
            if not open_now:
                return
            self._ref_open = True
            self._ref_miss = 0
            self.log("refinery terminal: open")
        full = ocr(to_png(im), self._lang)
        orders = []
        for line in full.splitlines():
            u = line.upper()
            if "PROCESS" not in u:
                continue
            t = re.search(r"\d{1,2}[:h]\s?\d{0,2}", line)
            rows = re.sub(r"[^A-Za-z0-9| .]", "", line).strip()[:120]
            orders.append({"no": len(orders) + 1, "time": t.group(0) if t else "", "rows": rows})
            if len(orders) >= 6:
                break
        if not orders and not open_now:
            self._ref_miss += 1
            if self._ref_miss >= 2:
                self._ref_open = False
                self.log("refinery terminal: gone")
            return
        self._ref_miss = 0
        place = ""
        for line in full.splitlines():
            if "REFIN" in line.upper():
                place = re.sub(r"[^A-Za-z0-9 -]", "", line).strip()[:60]
                break
        said = place + ";" + ";".join(o["time"] + o["rows"] for o in orders)
        if said == self._ref_sent:
            return
        self._ref_sent = said
        if self.on_ref:
            self.on_ref({"place": place, "orders": orders, "why": ""})
