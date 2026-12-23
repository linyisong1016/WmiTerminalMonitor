#!/usr/bin/env python3
"""发布便携版并整理目录结构。

用法：python tools/publish_portable.py [--out 目录] [--zip 压缩包路径] [--no-publish]

整理规则（均已实测可启动）：
  根目录     —— Wtm.App.exe、Wtm.App.dll（入口程序集，宿主按物理路径查找，必须留在根目录）、
                宿主引导库 hostfxr/hostpolicy 与 WinUI 原生库、XAML 产物（xbf/pri）、Assets
  runtime\\   —— .NET 托管运行库与第三方托管库（约 210 个）：键为裸文件名的条目由 deps.json
                改写路径后宿主直接加载；键带包内子路径的条目（如 Microsoft.WinUI.dll）由
                程序内 RuntimeProbe（模块初始化器）的 AssemblyLoadContext.Resolving 兜底加载
  optional\\  —— 本程序未使用的 Windows AI 推理库（onnxruntime/DirectML 等）与调试符号库，保留可删
  metadata\\  —— .winmd 元数据（运行时不需要）
  语言目录   只保留 zh-CN、en-us
"""
import argparse
import json
import os
import shutil
import struct
import subprocess
import sys
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CSPROJ = os.path.join(ROOT, "src", "Wtm.App", "Wtm.App.csproj")

# 入口程序集必须留在根目录
KEEP_ROOT = {"wtm.app.dll"}
# 可移入 optional\ 的原生库：AI 推理组件 + 调试/诊断符号库
OPTIONAL_PREFIXES = (
    "onnxruntime.dll", "DirectML.dll", "Microsoft.Windows.AI.", "NPUDetect.dll",
    "mscordaccore", "mscordbi", "mscorrc.dll", "Microsoft.DiaSymReader.Native.",
)
KEEP_LANGS = {"zh-CN", "en-us"}
KEEP_DIRS = {"runtime", "optional", "metadata", "Assets", "Microsoft.UI.Xaml"}


def is_managed(path):
    """PE 可选头数据目录第 15 项（CLR 运行时头）是否存在。"""
    with open(path, "rb") as f:
        d = f.read(4096)
        if d[:2] != b"MZ":
            return False
        pe = struct.unpack_from("<I", d, 0x3C)[0]
        if d[pe:pe + 4] != b"PE\0\0":
            return False
        opt = pe + 24
        magic = struct.unpack_from("<H", d, opt)[0]
        dd = opt + 96 if magic == 0x10B else opt + 112
        f.seek(dd + 14 * 8)
        _, size = struct.unpack("<II", f.read(8))
        return size != 0


def publish(out):
    if os.path.isdir(out):
        shutil.rmtree(out)
    cmd = [
        "dotnet", "publish", CSPROJ, "-c", "Release", "-r", "win-x64",
        "--self-contained", "true",
        "-p:PublishSingleFile=false",
        "-p:IncludeAllContentForSelfExtract=false",
        "-o", out,
    ]
    print("[1/4] dotnet publish ...")
    r = subprocess.run(cmd)
    if r.returncode != 0:
        sys.exit("dotnet publish 失败")


def organize(out):
    print("[2/4] 整理目录 ...")
    rt = os.path.join(out, "runtime")
    opt = os.path.join(out, "optional")
    meta = os.path.join(out, "metadata")
    for d in (rt, opt, meta):
        os.makedirs(d, exist_ok=True)

    # 全部托管库（入口程序集 Wtm.App.dll 除外）都可移入 runtime\\：
    #  - deps.json 中键为裸文件名的条目：改写路径为 runtime/<文件名>，宿主直接去该目录加载
    #  - deps.json 中键带包内子路径的条目（如 lib/net6.0-.../Microsoft.WinUI.dll）：宿主只按文件名在
    #    根目录探测，落空后由程序内的 RuntimeProbe（模块初始化器）从 runtime\\ 兜底加载
    deps_path = os.path.join(out, "Wtm.App.deps.json")
    with open(deps_path, encoding="utf-8") as f:
        deps = json.load(f)

    moved_rt = moved_opt = moved_meta = 0
    for f in list(os.listdir(out)):
        p = os.path.join(out, f)
        if not os.path.isfile(p):
            continue
        low = f.lower()
        if low.endswith(".winmd"):
            shutil.move(p, os.path.join(meta, f)); moved_meta += 1
        elif low.endswith(".dll") and low not in KEEP_ROOT and is_managed(p):
            shutil.move(p, os.path.join(rt, f)); moved_rt += 1
        elif low.endswith(".dll") and not is_managed(p) and low.startswith(tuple(x.lower() for x in OPTIONAL_PREFIXES)):
            shutil.move(p, os.path.join(opt, f)); moved_opt += 1

    # 语言目录：只留中英文
    lang_dirs = [d for d in os.listdir(out)
                 if os.path.isdir(os.path.join(out, d)) and d not in KEEP_DIRS
                 and d not in KEEP_LANGS and os.path.isdir(os.path.join(out, d))
                 and all(f.endswith(".mui") for f in os.listdir(os.path.join(out, d)))]
    for d in lang_dirs:
        shutil.rmtree(os.path.join(out, d))

    # 改写 deps.json：把已移入 runtime 的裸条目路径改为 runtime/<文件名>；带子路径的条目保持原样
    rewritten = 0
    for target in deps["targets"].values():
        for info in target.values():
            for sec in ("runtime", "resources"):
                secd = info.get(sec)
                if not secd:
                    continue
                new = {}
                for k, v in secd.items():
                    if "/" not in k and os.path.exists(os.path.join(rt, k)):
                        new["runtime/" + k] = v; rewritten += 1
                    else:
                        new[k] = v
                info[sec] = new
    with open(deps_path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(deps, f, ensure_ascii=False, indent=2)

    # 可选库（AI 推理/调试符号）若在 deps.json 有条目，把其路径也改指向 optional\\ 并不合适——它们不在 TPA 中，
    # 宿主按根目录找不到也不会影响启动；若其仍登记在 native 段且被引用，运行时会走程序内的兜底解析。

    print(f"      托管库→runtime\\ {moved_rt} 个，可选库→optional\\ {moved_opt} 个，元数据→metadata\\ {moved_meta} 个")
    print(f"      删除多余语言目录 {len(lang_dirs)} 个；deps.json 改写路径 {rewritten} 条")


def make_zip(out, zpath):
    print("[3/4] 打包 zip ...")
    if os.path.exists(zpath):
        os.remove(zpath)
    with zipfile.ZipFile(zpath, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for base, _, files in os.walk(out):
            for fn in files:
                full = os.path.join(base, fn)
                z.write(full, os.path.relpath(full, out))
    print(f"      {zpath}  ({os.path.getsize(zpath)/1048576:.1f} MB)")


def summary(out):
    tops = [f for f in os.listdir(out) if os.path.isfile(os.path.join(out, f))]
    dirs = [d for d in os.listdir(out) if os.path.isdir(os.path.join(out, d))]
    size = sum(os.path.getsize(os.path.join(b, f)) for b, _, fs in os.walk(out) for f in fs) / 1048576
    print(f"[4/4] 根目录文件 {len(tops)} 个，一级文件夹 {len(dirs)} 个（{', '.join(sorted(dirs))}），总大小 {size:.1f} MB")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=os.path.join(ROOT, "dist", "Wtm.App-win-x64"))
    ap.add_argument("--zip", default=None)
    ap.add_argument("--no-publish", action="store_true", help="只整理已有目录，不重新发布")
    a = ap.parse_args()
    if not a.no_publish:
        publish(a.out)
    organize(a.out)
    if a.zip:
        make_zip(a.out, a.zip)
    summary(a.out)


if __name__ == "__main__":
    main()
