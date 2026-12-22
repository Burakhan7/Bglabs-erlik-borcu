"""Core'un internal'larını gören assembly adlarını Unity istemcisindeki asmdef adlarıyla karşılaştırır.

InternalsVisibleTo imzasız bir assembly adına bakar: client/ altında aynı adlı bir asmdef olursa Unity
derlemesi kök seed'lerin (KolSeed, SeasonSeed) internal kurucusuna ve değerine erişebilir. Bu betik
böyle bir adı bulursa hata verir.

Liste kaynaktan okunur: core/ErlikBorcu.Core altındaki .cs dosyalarındaki [assembly: InternalsVisibleTo(...)]
öznitelikleri ve .csproj'daki <InternalsVisibleTo Include="..."/> öğeleri.

Deponun kökünden: python3 .github/scripts/check_internals_visible_to.py
"""

import json
import pathlib
import re
import subprocess
import sys

CORE = pathlib.Path("core/ErlikBorcu.Core")
CLIENT = "client"

ATTRIBUTE = re.compile(
    r"\[\s*assembly\s*:\s*(?:System\.Runtime\.CompilerServices\.)?InternalsVisibleTo(?:Attribute)?\s*\(\s*\"([^\",]+)"
)
CSPROJ_ITEM = re.compile(r"<InternalsVisibleTo\s+Include\s*=\s*\"([^\",]+)")
COMMENTS = re.compile(r"/\*.*?\*/|//[^\n]*", re.DOTALL)


def friend_assemblies():
    names = set()
    for path in sorted(CORE.rglob("*.cs")):
        if {"bin", "obj"} & set(path.parts):
            continue
        source = COMMENTS.sub("", path.read_text(encoding="utf-8-sig"))
        names.update(m.group(1).strip() for m in ATTRIBUTE.finditer(source))
    for path in sorted(CORE.glob("*.csproj")):
        names.update(m.group(1).strip() for m in CSPROJ_ITEM.finditer(path.read_text(encoding="utf-8-sig")))
    return names


def client_asmdefs():
    # İzlenen dosyalar ve henüz eklenmemiş ama .gitignore dışında kalanlar; Library/ gibi klasörler girmez.
    out = subprocess.run(
        ["git", "ls-files", "--cached", "--others", "--exclude-standard", "-z", "--", CLIENT],
        check=True, capture_output=True, text=True,
    ).stdout
    return sorted(p for p in out.split("\0") if p.lower().endswith(".asmdef"))


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    friends = friend_assemblies()
    if not friends:
        print("::error::Core'da InternalsVisibleTo bulunamadı; ayrıştırma bozulmuş olabilir.")
        return 1
    print("Core internal'larını görenler: " + ", ".join(sorted(friends)))

    lowered = {name.lower(): name for name in friends}
    asmdefs = client_asmdefs()
    failures = 0
    for path in asmdefs:
        try:
            name = json.loads(pathlib.Path(path).read_text(encoding="utf-8-sig")).get("name", "")
        except (OSError, ValueError) as error:
            print(f"::error file={path}::asmdef okunamadı: {error}")
            failures += 1
            continue
        friend = lowered.get(str(name).strip().lower())
        if friend is not None:
            print(
                f"::error file={path}::asmdef adı '{name}', Core'un InternalsVisibleTo listesindeki '{friend}' ile "
                "eşleşiyor. Bu Unity assembly'si kök seed'lere erişebilir; asmdef'i yeniden adlandır."
            )
            failures += 1

    print(f"{len(asmdefs)} asmdef tarandı, {failures} sorun.")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
