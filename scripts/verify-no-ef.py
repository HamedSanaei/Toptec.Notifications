from pathlib import Path
import json

root = Path(__file__).resolve().parents[1]
projects = sorted((root / "src").glob("*/*.csproj"))
projects += sorted((root / "tests").glob("*/*.csproj"))
projects += [root / "samples/Consumer/Consumer.csproj"]
assert projects, "No projects found"
for project in projects:
    assets = project.parent / "obj/project.assets.json"
    assert assets.is_file(), f"Restore {project.name} first"
    libraries = json.loads(assets.read_text(encoding="utf-8-sig"))["libraries"]
    forbidden = [name for name in libraries if name.lower().startswith("microsoft.entityframeworkcore")]
    assert not forbidden, (project.name, forbidden)
print(f"Verified {len(projects)} restored projects: no direct or transitive EF Core dependencies.")
