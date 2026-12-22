#!/usr/bin/env python3
"""Builds the street maps the apps draw without a map key: packages/nuqla_app/assets/maps/CITY.map.

The streets, water and names come from Overture Maps, whose transportation and base themes are
OpenStreetMap data under the ODbL: every map drawn from them must show "© OpenStreetMap".
Needs pyarrow and shapely, and downloads about 30 MB.
Usage: python3 tools/build-street-maps.py 2026-12-16.0

The file is a row of variable-length integers; packages/nuqla_app/lib/src/maps/street_data.dart and
backend/tests/Nuqla.LiveHost/Demo/DemoStreets.cs read it. Points are in 1/100000 of a degree, each
one written as its distance from the point before it. Two roads meet where they share a point.
"""
import os
import pathlib
import sys

import pyarrow.compute as pc
import pyarrow.dataset as ds
import pyarrow.fs as fs
import shapely
import shapely.ops
from shapely.geometry import LineString, box

CITIES = {  # west, south, east, north
    "sanaa": (44.10, 15.24, 44.28, 15.49),
    "aden": (44.92, 12.74, 45.08, 12.92),
    "taiz": (43.92, 13.52, 44.12, 13.66),
}
ROADS = {"motorway": 0, "trunk": 0, "primary": 1, "secondary": 2, "tertiary": 3,
         "residential": 4, "unclassified": 4, "living_street": 4}
ONE_WAY = 8
WATER, GREEN, PLACE = 0, 1, 2
OUT = pathlib.Path(__file__).resolve().parent.parent / "packages/nuqla_app/assets/maps"


def name(row):
    names = row["names"] or {}
    common = dict(names.get("common") or [])
    found = common.get("ar") or names.get("primary") or ""
    # The apps are Arabic, so a road known only by a foreign name or a number stays unnamed.
    return found if any("\u0600" <= c <= "\u06ff" for c in found) else ""


def download(release, theme, kind, columns, area):
    west, south, east, north = area
    where = ((pc.field("bbox", "xmin") < east) & (pc.field("bbox", "xmax") > west)
             & (pc.field("bbox", "ymin") < north) & (pc.field("bbox", "ymax") > south))
    s3 = fs.S3FileSystem(anonymous=True, region="us-west-2", proxy_options=os.environ.get("HTTPS_PROXY"),
                         tls_ca_file_path=os.environ.get("SSL_CERT_FILE"))
    table = ds.dataset(f"overturemaps-us-west-2/release/{release}/theme={theme}/type={kind}", filesystem=s3, format="parquet")
    return table.to_table(columns=columns, filter=where).to_pylist()


class Writer:
    def __init__(self):
        self.bytes, self.names, self.index, self.at = bytearray(), [], {}, (0, 0)

    def number(self, value):
        while value > 127:
            self.bytes.append(value & 127 | 128)
            value >>= 7
        self.bytes.append(value)

    def signed(self, value):
        self.number(value * 2 if value >= 0 else -value * 2 - 1)

    def label(self, text):
        if not text:
            return self.number(0)
        if text not in self.index:
            self.names.append(text)
            self.index[text] = len(self.names)
        self.number(self.index[text])

    def points(self, points):
        self.number(len(points))
        for point in points:
            self.signed(point[0] - self.at[0])
            self.signed(point[1] - self.at[1])
            self.at = point


def grid(coordinates):
    """Rounded (latitude, longitude) without repeats."""
    points = []
    for lng, lat in coordinates:
        point = (round(lat * 100000), round(lng * 100000))
        if not points or points[-1] != point:
            points.append(point)
    return points


def one_way(row):
    return any(r["access_type"] == "denied" and (r["when"] or {}).get("heading") == "backward"
               and not any((r["when"] or {}).get(k) for k in ("mode", "using", "recognized", "vehicle", "during"))
               for r in row["access_restrictions"] or [])


def pieces(geometry, connectors):
    """The road between one junction and the next, straightened by at most two metres."""
    cuts = sorted({0.0, 1.0, *(c["at"] for c in connectors or [])})
    for start, end in zip(cuts, cuts[1:]):
        part = shapely.ops.substring(geometry, start, end, normalized=True)
        if isinstance(part, LineString):
            yield list(part.simplify(0.00002).coords)


def build(release, city, area):
    frame, w = box(*area), Writer()
    areas = []
    for theme, kind, tone in (("base", "water", WATER), ("base", "land_use", GREEN)):
        for row in download(release, theme, kind, ["geometry", "subtype", "class", "bbox"], area):
            if tone == GREEN and row["class"] not in ("park", "garden", "farmland", "orchard", "cemetery", "pitch", "stadium", "grass"):
                continue
            if tone == WATER and row["subtype"] in ("physical", "spring", "human_made", "wastewater"):
                continue
            shape = shapely.from_wkb(row["geometry"])
            if shape.geom_type not in ("Polygon", "MultiPolygon"):
                continue
            shape = shape.intersection(frame).simplify(0.00005)
            for polygon in getattr(shape, "geoms", [shape]):
                if polygon.geom_type == "Polygon" and polygon.area > 1e-7:
                    areas.append((tone, polygon.area, grid(polygon.exterior.coords)))
    areas.sort(key=lambda a: (a[0] == WATER, -a[1]))
    w.number(len(areas))
    for tone, _, points in areas:
        w.number(tone)
        w.points(points)

    roads = []
    for row in download(release, "transportation", "segment",
                        ["geometry", "names", "class", "connectors", "access_restrictions", "bbox"], area):
        rank = ROADS.get(row["class"])
        if rank is None:
            continue
        for coordinates in pieces(shapely.from_wkb(row["geometry"]), row["connectors"]):
            points = grid(coordinates)
            if len(points) > 1 and frame.contains(shapely.Point(points[0][1] / 1e5, points[0][0] / 1e5)):
                roads.append((rank, one_way(row), name(row), points))
    # Neighbours follow each other, which keeps the numbers small.
    roads.sort(key=lambda r: (r[0], r[3][0][0] // 400, r[3][0][1]))
    w.number(len(roads))
    for rank, single, label, points in roads:
        w.number(rank | (ONE_WAY if single else 0))
        w.label(label)
        w.points(points)

    places = {}
    for row in download(release, "divisions", "division", ["geometry", "names", "subtype", "class", "bbox"], area):
        point, label = shapely.from_wkb(row["geometry"]), name(row)
        if label and row["subtype"] in ("macrohood", "neighborhood", "microhood") and frame.contains(point):
            places.setdefault(label, (0 if row["subtype"] == "macrohood" else 1, grid(point.coords)))
    w.number(len(places))
    for label, (size, points) in sorted(places.items(), key=lambda p: p[1][0]):
        w.number(size)
        w.label(label)
        w.points(points)

    head = Writer()
    head.number(1)
    for edge in (area[1], area[0], area[3], area[2]):
        head.signed(round(edge * 100000))
    head.number(len(w.names))
    for text in w.names:
        raw = text.encode()
        head.number(len(raw))
        head.bytes += raw
    (OUT / f"{city}.map").write_bytes(bytes(head.bytes + w.bytes))
    print(city, "roads", len(roads), "areas", len(areas), "places", len(places), "names", len(w.names), "bytes", len(head.bytes) + len(w.bytes))


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for city in sys.argv[2:] or CITIES:
        build(sys.argv[1], city, CITIES[city])
