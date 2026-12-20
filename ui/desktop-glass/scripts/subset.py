"""Optional, offline only. Build an OFL subset of Noto Sans SC with a distinct family name."""
from pathlib import Path
import sys
from fontTools import subset
from fontTools.ttLib import TTFont

src, destination, site = map(Path, sys.argv[1:4])
font = TTFont(src)
if "Noto Sans SC" not in str(font["name"].getDebugName(1)) or "fvar" not in font:
    raise ValueError("Expected a Noto Sans SC variable font")
charset = set(range(32, 127)) | set(range(0x3000, 0x3040)) | set(range(0xff01, 0xff60))
for i in range(0xb0, 0xf8):
    for j in range(0xa1, 0xff):
        charset.update(map(ord, bytes((i, j)).decode("gb2312", errors="ignore")))
for f in site.rglob("*"):
    if f.suffix.lower() in (".html", ".css", ".js", ".mjs", ".json", ".txt", ".svg"):
        charset.update(map(ord, f.read_text(encoding="utf8")))
if len(sys.argv) > 4:
    charset.update(map(ord, Path(sys.argv[4]).read_text(encoding="utf8")))
opts = subset.Options()
opts.name_IDs = ["*"]
sub = subset.Subsetter(options=opts)
sub.populate(unicodes=charset)
sub.subset(font)
# Strip legacy family variants and use our own identity for the modified face.
names = font["name"]
labels = {1:"Glass Common", 3:"GlassCommon-Regular-1", 4:"Glass Common Regular",
          6:"GlassCommon-Regular", 16:"Glass Common", 21:"Glass Common", 25:"GlassCommon"}
for record in names.names:
    if record.nameID in labels:
        record.string = labels[record.nameID].encode(record.getEncoding())
font.flavor = "woff2"
font.save(destination)
print("Subset:", len(font.getBestCmap()), "code points")
