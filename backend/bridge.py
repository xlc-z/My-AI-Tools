#!/usr/bin/env python3
"""MusicUnlock 桌面界面与 music_unlock Python 解密后端之间的桥接脚本。

界面 exe 只负责收集文件、输出格式、输出目录与参数，然后启动本脚本并把一个
JSON 任务写到 stdin；本脚本导入同目录的 ``music_unlock`` 源码执行解密/转码/写标签，
把结果以逐行 JSON 事件写到 stdout。解密代码全部在这里（外部 Python 源码），
不会编译进 exe。
"""
from __future__ import annotations

import json
import os
import sys
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))


def _force_utf8() -> None:
    for stream in (sys.stdin, sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8", errors="replace")
        except Exception:
            pass


def emit(**payload) -> None:
    sys.stdout.write(json.dumps(payload, ensure_ascii=True, separators=(",", ":")) + "\n")
    sys.stdout.flush()


def _unique_path(directory: Path, stem: str, ext: str, force: bool) -> Path | None:
    candidate = directory / f"{stem}.{ext}"
    if not candidate.exists() or force:
        return candidate
    for i in range(1, 1000):
        candidate = directory / f"{stem} ({i}).{ext}"
        if not candidate.exists():
            return candidate
    return None


def _run_job(req: dict) -> None:
    from music_unlock.errors import UnlockError
    from music_unlock.formats import pick_decoder
    from music_unlock.formats.base import DecodeOptions
    from music_unlock.tags import embed
    from music_unlock.transcode import transcode

    src = Path(req["input"])
    out_dir = Path(req["outputDir"])
    target = req.get("target") or None
    embed_cover = bool(req.get("embedCover", True))
    force = bool(req.get("force", False))
    ffmpeg = req.get("ffmpeg") or None

    decode_opts = DecodeOptions(
        ekey=(req.get("ekey") or None),
        ekey_db=Path(req["ekeyDb"]) if req.get("ekeyDb") else None,
        kgm_key=Path(req["kgmKey"]) if req.get("kgmKey") else None,
        kgg_db=Path(req["kggDb"]) if req.get("kggDb") else None,
    )

    tmp_path: Path | None = None
    raw_path: Path | None = None
    try:
        emit(event="job", status="running", progress=15, message="读取并解密…")
        decoder = pick_decoder(src)
        tag = f"{os.getpid()}_{uuid.uuid4().hex[:8]}"
        streaming = hasattr(decoder, "decode_to_file")
        out_dir.mkdir(parents=True, exist_ok=True)
        if streaming:
            raw_path = out_dir / f".musicunlock_{tag}.raw"
            result = decoder.decode_to_file(src, decode_opts, raw_path)
            if not raw_path.exists() or raw_path.stat().st_size <= 0:
                raise UnlockError("解密结果为空")
        else:
            result = decoder.decode(src, decode_opts)
            if not result.payload:
                raise UnlockError("解密结果为空")

        ext = target or result.suggested_extension
        final = _unique_path(out_dir, src.stem, ext, force)
        if final is None:
            raise UnlockError("输出目录里同名文件过多，无法自动命名")

        tmp_path = out_dir / f".musicunlock_{tag}.{ext}"
        need_transcode = bool(target) and result.container != target

        if streaming:
            if need_transcode:
                emit(event="job", status="running", progress=55, message=f"正在转码为 {ext.upper()}…")
                transcode(raw_path, tmp_path, target, ffmpeg)
                raw_path.unlink(missing_ok=True)
                raw_path = None
            else:
                emit(event="job", status="running", progress=50, message=f"正在写出 {ext.upper()}…")
                os.replace(str(raw_path), str(tmp_path))
                raw_path = None
        elif need_transcode:
            raw_path = out_dir / f".musicunlock_{tag}.raw"
            raw_path.write_bytes(result.payload)
            emit(event="job", status="running", progress=55, message=f"正在转码为 {ext.upper()}…")
            transcode(raw_path, tmp_path, target, ffmpeg)
            raw_path.unlink(missing_ok=True)
            raw_path = None
        else:
            emit(event="job", status="running", progress=50, message=f"正在写出 {ext.upper()}…")
            tmp_path.write_bytes(result.payload)

        # 只在目标容器本身支持标签/封面时写入，避免把 ID3 等标签写进 WAV/OGG 破坏输出
        if embed_cover and ext in ("mp3", "flac", "m4a") and (result.tags or result.cover):
            emit(event="job", status="running", progress=85, message="正在写入标签与封面…")
            embed(ext, tmp_path, result.tags, result.cover)

        emit(event="job", status="running", progress=95, message="正在保存输出文件…")
        os.replace(str(tmp_path), str(final))
        tmp_path = None
        emit(
            event="job",
            status="done",
            progress=100,
            output=str(final),
            message=f"{result.container} -> {ext}",
            container=result.container,
            source=result.source or "",
        )
    finally:
        for p in (tmp_path, raw_path):
            if p is not None:
                try:
                    p.unlink(missing_ok=True)
                except OSError:
                    pass


def main() -> int:
    raw = sys.stdin.readline()
    if not raw.strip():
        emit(event="job", status="failed", message="界面没有传入任务数据")
        return 2
    try:
        req = json.loads(raw)
    except Exception as exc:
        emit(event="job", status="failed", message=f"任务 JSON 无效：{exc}")
        return 2

    try:
        _run_job(req)
        return 0
    except Exception as exc:
        try:
            from music_unlock.errors import UnlockError

            if isinstance(exc, UnlockError):
                msg = str(exc)
            else:
                msg = f"{type(exc).__name__}: {exc}"
        except Exception:
            msg = f"{type(exc).__name__}: {exc}"
        emit(event="job", status="failed", message=msg)
        return 0


if __name__ == "__main__":
    raise SystemExit(main())
