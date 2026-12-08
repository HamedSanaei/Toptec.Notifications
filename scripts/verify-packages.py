import pathlib
import sys
import zipfile
import xml.etree.ElementTree as ET

root = pathlib.Path(sys.argv[1])
expected = {
    "Domain": set(),
    "Application": {"Domain"},
    "ClientSdk": {"Domain"},
    "Infrastructure": {"Domain", "Application"},
    "Hosting": {"Application", "ClientSdk", "Infrastructure"},
}
prefix = "Toptec.Notifications."
packages = list(root.glob("*.nupkg"))
assert len(packages) == 5, packages
for suffix, dependencies in expected.items():
    path = root / f"{prefix}{suffix}.0.1.0.nupkg"
    with zipfile.ZipFile(path) as archive:
        for tfm in ("net8.0", "net10.0"):
            assert f"lib/{tfm}/{prefix}{suffix}.dll" in archive.namelist(), path
        nuspec = ET.fromstring(archive.read(f"{prefix}{suffix}.nuspec"))
        assert nuspec.findtext(".//{*}version") == "0.1.0", path
        groups = nuspec.findall(".//{*}group")
        assert len(groups) == 2 or not dependencies, path
        for group in groups:
            internal = {d.attrib["id"][len(prefix):] for d in group.findall("{*}dependency")
                        if d.attrib["id"].startswith(prefix)}
            assert internal == dependencies, (path, internal)
            for dep in group.findall("{*}dependency"):
                if dep.attrib["id"].startswith(prefix):
                    assert dep.attrib["version"] in ("0.1.0", "[0.1.0]"), dep.attrib
print("Verified 5 packages, target assemblies and internal dependency metadata.")
