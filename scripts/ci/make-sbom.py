#!/usr/bin/env python3
"""Write a CycloneDX 1.5 SBOM for the TimeTug for Windows Store package.

Reads the NuGet libraries from the Release project.assets.json files when a
build has produced them, or falls back to the exact central package versions in
Directory.Packages.props. Usage:
  python scripts/ci/make-sbom.py --version 1.2.3 --output build/release/TimeTug.cdx.json
"""
import argparse
import json
import pathlib
import uuid
import xml.etree.ElementTree as ElementTree
from datetime import datetime, timezone


def read_assets(root):
    packages = {}
    for assets in sorted((root / "src" / "TimeTug.App").rglob("project.assets.json")):
        try:
            data = json.loads(assets.read_text(encoding="utf-8-sig"))
        except (OSError, ValueError):
            continue
        for key, value in (data.get("libraries") or {}).items():
            if not isinstance(value, dict) or value.get("type") != "package":
                continue
            if "/" not in key:
                continue
            name, version = key.split("/", 1)
            packages[(name, version)] = value.get("sha512", "")
    return packages


def read_central(root):
    packages = {}
    props = root / "Directory.Packages.props"
    if not props.is_file():
        return packages
    tree = ElementTree.parse(props)
    for element in tree.getroot().iter():
        name = element.get("Include")
        version = element.get("Version")
        if name and version:
            packages[(name, version)] = ""
    return packages


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", default=".")
    parser.add_argument("--version", required=True)
    parser.add_argument("--platform", default="")
    parser.add_argument("--output", required=True)
    args = parser.parse_args()

    root = pathlib.Path(args.root).resolve()
    packages = read_assets(root)
    source = "Release project.assets.json"
    if not packages:
        packages = read_central(root)
        source = "Directory.Packages.props (central exact versions)"
    if not packages:
        raise SystemExit("No NuGet packages found for the SBOM")

    platform = f"-{args.platform}" if args.platform else ""
    component_ref = f"pkg:generic/timetug-windows{platform}@{args.version}"
    components = []
    for name, version in sorted(packages, key=lambda item: (item[0].lower(), item[1])):
        component = {
            "type": "library",
            "bom-ref": f"pkg:nuget/{name.lower()}@{version}",
            "name": name,
            "version": version,
            "purl": f"pkg:nuget/{name}@{version}",
        }
        components.append(component)

    serial = uuid.uuid5(uuid.NAMESPACE_URL, f"https://github.com/binary-companion/timetug-windows/sbom/{args.version}{platform}")
    document = {
        "bomFormat": "CycloneDX",
        "specVersion": "1.5",
        "serialNumber": f"urn:uuid:{serial}",
        "version": 1,
        "metadata": {
            "timestamp": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
            "tools": {
                "components": [
                    {"type": "application", "name": "timetug-make-sbom", "version": "1"}
                ]
            },
            "component": {
                "type": "application",
                "bom-ref": component_ref,
                "name": "TimeTug for Windows",
                "version": args.version,
            },
            "properties": [
                {"name": "sbom.source", "value": source},
            ],
        },
        "components": components,
        "dependencies": [
            {
                "ref": component_ref,
                "dependsOn": [component["bom-ref"] for component in components],
            }
        ],
    }

    output = pathlib.Path(args.output)
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(document, indent=2) + "\n", encoding="utf-8")
    print(f"Wrote SBOM with {len(components)} components from {source} to {output}")


if __name__ == "__main__":
    main()
