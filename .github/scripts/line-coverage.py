"""Merge Coverlet Cobertura reports and print Invoklet's line coverage."""
import sys
from pathlib import Path
from xml.etree import ElementTree


def line_coverage(reports):
    coverage = {}
    for report in reports:
        root = ElementTree.parse(report).getroot()
        for package in root.findall("./packages/package"):
            assembly = package.attrib["name"]
            is_invoklet = assembly.lower() == "invoklet" or assembly.startswith("Invoklet.")
            if not is_invoklet or any(
                part in ("Tests", "Fixtures") or part.endswith("Tests")
                for part in assembly.split(".")
            ):
                continue
            for source in package.findall("./classes/class"):
                for line in source.findall("./lines/line"):
                    key = (assembly, source.attrib["filename"], line.attrib["number"])
                    coverage[key] = coverage.get(key, False) or int(line.attrib["hits"]) > 0

    if not coverage:
        raise SystemExit("No Invoklet production lines found in the coverage reports.")
    return f"{sum(coverage.values()) / len(coverage):.1%}"


if __name__ == "__main__":
    print(line_coverage(Path(sys.argv[1]).rglob("coverage.cobertura.xml")))
