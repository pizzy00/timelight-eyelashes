"""deploy_eyelashes.py:
Installs KlsEyelashes into local Steam Kenshi mods, and optionally stages or deploys live to hs6000.

Usage:
  python deploy_eyelashes.py                 # Local install only (G:\SteamLibrary\...\Kenshi\mods\KlsEyelashes)
  python deploy_eyelashes.py --stage-hs6000  # Copy files to hs6000 staging/mods (no mods.cfg edit, no restart)
  python deploy_eyelashes.py --live-hs6000   # Stage on hs6000, add KlsEyelashes.mod after KlsLivingEyes.mod, reload Meitou
"""

from __future__ import annotations

import argparse
import shutil
import subprocess
import tarfile
import time
from pathlib import Path

PROJ_DIR = Path(r"c:\Users\PatrickMcKee\Documents\Dev-Fun\kls-eyelashes")
OUT_MOD = PROJ_DIR / "out" / "KlsEyelashes"
LOCAL_MOD_DST = Path(r"G:\SteamLibrary\steamapps\common\Kenshi\mods\KlsEyelashes")
LOCAL_MODS_CFG = Path(r"G:\SteamLibrary\steamapps\common\Kenshi\data\mods.cfg")


def verify_staged_package() -> float:
    required = ["KlsEyelashes.mod", "Meitou.Tests.dll", "meitou.json", "eyelashes_config.example.json"]
    for req in required:
        p = OUT_MOD / req
        if not p.exists():
            raise FileNotFoundError(f"Missing required mod file: {p}")
    total_kb = sum(f.stat().st_size for f in OUT_MOD.rglob("*") if f.is_file()) / 1024.0
    return total_kb


def ensure_after_living_eyes(lines: list[str]) -> list[str]:
    clean = [ln for ln in lines if ln.strip() != "KlsEyelashes.mod"]
    try:
        idx = clean.index("KlsLivingEyes.mod")
        clean.insert(idx + 1, "KlsEyelashes.mod")
    except ValueError:
        clean.append("KlsEyelashes.mod")
    return clean


def install_local(add_to_local_cfg: bool = True) -> None:
    total_kb = verify_staged_package()
    if LOCAL_MOD_DST.exists():
        shutil.rmtree(LOCAL_MOD_DST)
    shutil.copytree(OUT_MOD, LOCAL_MOD_DST)
    print(f"[local] Installed KlsEyelashes ({total_kb:.1f} KB) -> {LOCAL_MOD_DST}")

    if add_to_local_cfg and LOCAL_MODS_CFG.exists():
        lines = LOCAL_MODS_CFG.read_text(encoding="utf-8", errors="ignore").splitlines()
        new_lines = ensure_after_living_eyes(lines)
        if new_lines != lines:
            LOCAL_MODS_CFG.write_text("\n".join(new_lines) + "\n", encoding="utf-8", newline="\n")
            print(f"[local] Wired KlsEyelashes.mod into {LOCAL_MODS_CFG}")
        else:
            print(f"[local] KlsEyelashes.mod already wired in {LOCAL_MODS_CFG}")


def deploy_hs6000(live_restart: bool) -> None:
    total_kb = verify_staged_package()
    tar_path = PROJ_DIR / "kls_eyelashes_bundle.tar"
    with tarfile.open(tar_path, "w") as tf:
        tf.add(OUT_MOD, arcname="KlsEyelashes")
    print(f"[hs6000] Packed KlsEyelashes ({total_kb:.1f} KB). Uploading to hs6000...")
    subprocess.run(["scp", str(tar_path), "hs6000:/tmp/kls_eyelashes_bundle.tar"], check=True)
    tar_path.unlink(missing_ok=True)

    wire_and_restart = ""
    if live_restart:
        wire_and_restart = r"""
cp -p "$H/meitou/mods.cfg" "$H/meitou/mods.cfg.bak-$(date +%m%d-%H%M)-eyelashes"
python3 -c '
p = "/home/pizzy/meitou/mods.cfg"
lines = open(p).read().splitlines()
clean = [ln for ln in lines if ln.strip() != "KlsEyelashes.mod"]
if "KlsLivingEyes.mod" in clean:
    clean.insert(clean.index("KlsLivingEyes.mod") + 1, "KlsEyelashes.mod")
else:
    clean.append("KlsEyelashes.mod")
open(p, "w").write("\n".join(clean) + "\n")
'
STAMP=$(date +%m%d-%H%M%S)
echo "Triggering clean live reload via meitou/restart.sh..."
systemd-run --user --scope --quiet --unit "kls-game-start-$STAMP" bash "$H/meitou/restart.sh"
sleep 4
B=$(ls -1dt "$H"/meitou/*/Meitou-* 2>/dev/null | head -n 1)
grep -a "kls-eyelashes" "$B/log.txt" | tail -n 10 || true
"""

    remote_sh = (
        r"""
set -e
H=/home/pizzy
D=$H/meitou/hires_textures
K=$H/.local/share/Steam/steamapps/common/Kenshi
R=/dev/shm/kenshi_ram

rm -rf "$D/KlsEyelashes"
tar -xf /tmp/kls_eyelashes_bundle.tar -C "$D"
rm -f /tmp/kls_eyelashes_bundle.tar

mkdir -p "$K/mods/KlsEyelashes"
rsync -a --delete "$D/KlsEyelashes/" "$K/mods/KlsEyelashes/"
if [ -d "$R/mods" ]; then
  mkdir -p "$R/mods/KlsEyelashes"
  rsync -a --delete "$D/KlsEyelashes/" "$R/mods/KlsEyelashes/"
fi
echo "Staged KlsEyelashes on hs6000 OK"
"""
        + wire_and_restart
    )

    sh_local = PROJ_DIR / "_deploy_eyelashes.sh"
    sh_local.write_text(remote_sh.strip() + "\n", encoding="utf-8", newline="\n")
    try:
        subprocess.run(["scp", str(sh_local), "hs6000:/tmp/deploy_eyelashes.sh"], check=True)
        res = subprocess.run(
            ["ssh", "hs6000", "bash /tmp/deploy_eyelashes.sh && rm -f /tmp/deploy_eyelashes.sh"],
            capture_output=True,
            text=True,
        )
        print(res.stdout)
        if res.stderr:
            print(res.stderr)
        if res.returncode != 0:
            raise RuntimeError(f"hs6000 deploy failed with rc={res.returncode}")
    finally:
        sh_local.unlink(missing_ok=True)


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage-hs6000", action="store_true", help="Copy KlsEyelashes to hs6000 without restarting Meitou")
    ap.add_argument("--live-hs6000", action="store_true", help="Deploy to hs6000, add to mods.cfg, and reload Meitou")
    ap.add_argument("--no-local-cfg", action="store_true", help="Skip editing local data/mods.cfg")
    args = ap.parse_args()

    t0 = time.time()
    install_local(add_to_local_cfg=not args.no_local_cfg)
    if args.live_hs6000:
        deploy_hs6000(live_restart=True)
    elif args.stage_hs6000:
        deploy_hs6000(live_restart=False)
    print(f"[done] Finished in {time.time() - t0:.1f}s")


if __name__ == "__main__":
    main()
