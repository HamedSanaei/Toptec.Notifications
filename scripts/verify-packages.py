import pathlib
import sys
import zipfile
import xml.etree.ElementTree as ET

root = pathlib.Path(sys.argv[1])
repository = pathlib.Path(__file__).resolve().parents[1]
version = ET.parse(repository / "Directory.Build.props").findtext(".//Version")
readme = (repository / "README.md").read_bytes()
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
    path = root / f"{prefix}{suffix}.{version}.nupkg"
    with zipfile.ZipFile(path) as archive:
        assert archive.read("README.md") == readme, (path, "README differs from source")
        for tfm in ("net8.0", "net10.0"):
            assert f"lib/{tfm}/{prefix}{suffix}.dll" in archive.namelist(), path
            documentation_path = f"lib/{tfm}/{prefix}{suffix}.xml"
            assert documentation_path in archive.namelist(), (path, documentation_path)
            documentation = ET.fromstring(archive.read(documentation_path))
            assert documentation.findtext("./assembly/name") == f"{prefix}{suffix}", documentation_path
            members = documentation.findall("./members/member")
            assert members, (path, "missing XML documentation members")
            assert all(member.find("summary") is not None or member.find("inheritdoc") is not None
                       for member in members), (path, "undocumented XML member")
            assert any(member.find("example") is not None for member in members), (path, "missing examples")
            print(f"{prefix}{suffix} ({tfm}): {len(members)} documented members")
        nuspec = ET.fromstring(archive.read(f"{prefix}{suffix}.nuspec"))
        assert nuspec.findtext(".//{*}version") == version, path
        assert nuspec.findtext(".//{*}readme") == "README.md", path
        assert nuspec.findtext(".//{*}releaseNotes"), path
        assert not any(d.attrib["id"].lower().startswith("microsoft.entityframeworkcore")
                       for d in nuspec.findall(".//{*}dependency")), (path, "EF Core dependency")
        groups = nuspec.findall(".//{*}group")
        assert len(groups) == 2 or not dependencies, path
        for group in groups:
            internal = {d.attrib["id"][len(prefix):] for d in group.findall("{*}dependency")
                        if d.attrib["id"].startswith(prefix)}
            assert internal == dependencies, (path, internal)
            for dep in group.findall("{*}dependency"):
                if dep.attrib["id"].startswith(prefix):
                    assert dep.attrib["version"] in (version, f"[{version}]"), dep.attrib
print("Verified 5 packages, target assemblies, README, release notes, XML documentation and internal dependency metadata.")
