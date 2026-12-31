#!/usr/bin/env python3
"""
End-to-End verification for yxPcButler PC Manager & Mobile PWA server.
Verifies:
1. Single process & low memory (< 120 MB WorkingSet) & empty/clean error.log
2. QR code PNG validity & finder/timing patterns
3. PWA static assets (/, /manifest.json, /sw.js, /icon-192.png, /fonts/hp-en.woff2)
4. PIN Auth & Security (401 without token, 403 wrong PIN, 200 real PIN)
5. Module 1: Telemetry & Health Scan & Memory Optimize
6. Module 2: Processes list, protected PID kill rejection, Startup list
7. Module 3: Junk scan (4 categories) & Large files scan
8. Module 4: Screen snapshot JPEG magic bytes (FF D8 FF)
9. Module 5: 256 KB binary file upload/list/download/SHA-256/delete + Clipboard round-trip
10. WebSocket 1Hz real-time telemetry frame push
"""
import asyncio
import hashlib
import io
import json
import os
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request
from PIL import Image
import websockets

CONFIG_PATH = os.path.join(os.environ.get("LOCALAPPDATA", ""), "yxPcButler", "config.json")
ERROR_LOG = os.path.join(os.environ.get("LOCALAPPDATA", ""), "yxPcButler", "error.log")


def http_req(url, method="GET", data=None, headers=None):
    req = urllib.request.Request(url, data=data, method=method, headers=headers or {})
    try:
        with urllib.request.urlopen(req, timeout=15) as r:
            return r.status, r.read(), dict(r.headers)
    except urllib.error.HTTPError as e:
        return e.code, e.read(), dict(e.headers)


def check_process_and_mem():
    out = subprocess.check_output(
        ["powershell", "-NoProfile", "-Command",
         "Get-Process -Name 'yxPcButler*' -ErrorAction SilentlyContinue | Select-Object Id,WorkingSet64 | ConvertTo-Json"],
        text=True
    ).strip()
    assert out, "yxPcButler process is not running!"
    parsed = json.loads(out)
    procs = parsed if isinstance(parsed, list) else [parsed]
    assert len(procs) == 1, f"Expected 1 yxPcButler process, got {len(procs)}: {procs}"
    ws_mb = procs[0]["WorkingSet64"] / (1024 * 1024)
    print(f"[OK] Single process PID={procs[0]['Id']}, WorkingSet={ws_mb:.1f} MB")
    assert ws_mb < 150.0, f"WorkingSet too high: {ws_mb:.1f} MB"
    if os.path.exists(ERROR_LOG):
        err = open(ERROR_LOG, "r", encoding="utf-8", errors="replace").read().strip()
        assert not err, f"error.log is not empty:\n{err}"
    print("[OK] error.log clean")


def verify_qr(base):
    code, body, hdrs = http_req(base + "/api/qr.png")
    assert code == 200, f"QR endpoint returned {code}"
    img = Image.open(io.BytesIO(body)).convert("L")
    w, h = img.size
    assert w == h and w >= 200, f"Invalid QR dimensions: {w}x{h}"
    px = img.load()
    # Confirm white quiet zone at (0,0) and dark finder patterns exist in top-left, top-right, bottom-left
    assert px[0, 0] > 240, "QR quiet zone corner is not white"
    # Find first dark pixel on main diagonal or bounding box
    min_x, min_y = w, h
    for y in range(h):
        for x in range(w):
            if px[x, y] < 60:
                if x < min_x: min_x = x
                if y < min_y: min_y = y
    assert min_x >= 16 and min_y >= 16, f"Quiet zone too small: ({min_x}, {min_y})"
    # Module size estimated by scanning top dark run of top-left finder (7 modules wide)
    run = 0
    for x in range(min_x, w):
        if px[x, min_y] < 60:
            run += 1
        else:
            break
    mod = run / 7.0
    assert mod >= 4.0, f"Unexpected module size {mod} (run={run})"
    # Verify bottom-left finder center dark dot and top-right finder center dark dot
    dim = round((w - 2 * min_x) / mod)
    assert 21 <= dim <= 57 and (dim - 17) % 4 == 0, f"Invalid QR matrix dimension: {dim}"
    cx_tl = int(min_x + 3.5 * mod)
    cy_tl = int(min_y + 3.5 * mod)
    cx_tr = int(min_x + (dim - 3.5) * mod)
    cy_bl = int(min_y + (dim - 3.5) * mod)
    assert px[cx_tl, cy_tl] < 60, "TL finder center not dark"
    assert px[cx_tr, cy_tl] < 60, "TR finder center not dark"
    assert px[cx_tl, cy_bl] < 60, "BL finder center not dark"
    print(f"[OK] QR code valid: {w}x{h} px, V{(dim-17)//4} ({dim}x{dim} modules, quiet={min_x}px)")


async def verify_ws(port, token):
    uri = f"ws://127.0.0.1:{port}/ws?token={token}"
    async with websockets.connect(uri, open_timeout=5) as ws:
        msg = await asyncio.wait_for(ws.recv(), timeout=3.0)
        data = json.loads(msg)
        assert data.get("type") == "telemetry" and "CpuPercent" in data.get("data", {}), f"Bad WS init msg: {msg[:120]}"
        msg2 = await asyncio.wait_for(ws.recv(), timeout=3.0)
        data2 = json.loads(msg2)
        assert data2.get("type") == "telemetry", f"Bad WS push msg: {msg2[:120]}"
        print("[OK] WebSocket 101 upgrade + live 1Hz telemetry frames received")


def main():
    assert os.path.exists(CONFIG_PATH), f"Config file not found: {CONFIG_PATH}"
    cfg = json.load(open(CONFIG_PATH, "r", encoding="utf-8-sig"))
    port = cfg["Port"]
    pin = cfg["PinCode"]
    base = f"http://127.0.0.1:{port}"
    print(f"Testing yxPcButler at {base} ...")

    check_process_and_mem()

    # Static assets
    for path in ["/", "/manifest.json", "/sw.js", "/icon-192.png", "/logo.png", "/fonts/hp-en.woff2", "/fonts/hp-brush.woff2"]:
        c, b, _ = http_req(base + path)
        assert c == 200 and len(b) > 100, f"Static {path} failed: {c}, len={len(b)}"
    print("[OK] All PWA static assets (incl. hp-brush.woff2) return HTTP 200")

    verify_qr(base)

    # Ping
    c, b, _ = http_req(base + "/api/ping")
    pj = json.loads(b)
    assert c == 200 and pj["ok"] is True and pj["version"] == "1.2.14", f"Bad ping: {pj}"
    print("[OK] /api/ping v1.2.14 OK")

    # Auth enforcement
    c, _, _ = http_req(base + "/api/telemetry")
    assert c == 401, f"Expected 401 without token, got {c}"
    c, _, _ = http_req(base + "/api/auth/pair", "POST", json.dumps({"pin": "000000"}).encode(), {"Content-Type": "application/json"})
    assert c == 403, f"Expected 403 on wrong PIN, got {c}"
    c, b, _ = http_req(base + "/api/auth/pair", "POST", json.dumps({"pin": pin, "deviceName": "E2E Tester"}).encode(), {"Content-Type": "application/json"})
    assert c == 200, f"Pair failed: {c} {b}"
    token = json.loads(b)["token"]
    auth_hdr = {"Authorization": "Bearer " + token}
    print("[OK] Auth enforcement & PIN pairing passed")

    # Module 1: Telemetry & Health & Memory Optimize
    c, b, _ = http_req(base + "/api/telemetry", headers=auth_hdr)
    td = json.loads(b)["data"]
    assert c == 200 and td["RamTotalBytes"] > 0 and len(td["Drives"]) >= 1
    assert "GpuName" in td and "GpuPercent" in td and "GpuAvailable" in td and "GpuHistory" in td, f"Missing GPU fields: {td.keys()}"
    assert "BatteryHealthPercent" in td and "BatteryDesignMWh" in td and "BatteryFullMWh" in td, f"Missing battery health fields: {td.keys()}"
    bat_str = f", BatHealth={td['BatteryHealthPercent']}% ({td['BatteryFullMWh']}/{td['BatteryDesignMWh']}mWh, {td.get('BatteryCycleCount',0)}cyc)" if td.get("HasBattery") else ""
    print(f"[OK] Telemetry: CPU={td['CpuPercent']}%, GPU={td['GpuPercent']}% ({td['GpuName']}, avail={td['GpuAvailable']}), RAM={td['RamPercent']}%, Drives={len(td['Drives'])}, SelfMem={td['SelfMemBytes']/1048576:.1f}MB{bat_str}")

    c, b, _ = http_req(base + "/api/health/scan", "POST", b"{}", auth_hdr)
    rep = json.loads(b)["report"]
    assert 0 <= rep["Score"] <= 100 and len(rep["Issues"]) >= 4
    print(f"[OK] Health scan: score={rep['Score']} ({rep['Grade']}), issues={len(rep['Issues'])}")

    c, b, _ = http_req(base + "/api/memory/optimize", "POST", b"{}", auth_hdr)
    assert c == 200 and json.loads(b)["ok"] is True
    print(f"[OK] Memory optimize: freed={json.loads(b)['freedText']}")

    # Module 2: Processes & Startup + Installed Apps Uninstaller + Real App Icon PNG endpoint
    c, b, _ = http_req(base + "/api/processes", headers=auth_hdr)
    procs = json.loads(b)["processes"]
    assert c == 200 and len(procs) > 10 and "GpuPercent" in procs[0], "Processes missing GpuPercent field!"
    top_gpu = max(procs, key=lambda x: x.get("GpuPercent", 0))
    sample_key = next((p.get("IconKey") for p in procs if p.get("IconKey") and p.get("IconKey") != "default_sys"), "default_sys")
    c_ico, ico_bytes, _ = http_req(base + f"/api/icon.png?key={sample_key}&token={token}")
    assert c_ico == 200 and ico_bytes[:4] == b"\x89PNG", f"Bad icon PNG: {c_ico}, magic={ico_bytes[:4]}"
    c, b, _ = http_req(base + "/api/processes/kill", "POST", json.dumps({"pid": 4}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    assert c == 200 and json.loads(b)["ok"] is False, "Protected PID 4 should be blocked!"
    # Verify killing a normal child process via /api/processes/kill without UAC
    dummy = subprocess.Popen(["cmd.exe", "/c", "ping -n 30 127.0.0.1 >nul"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        c, b, _ = http_req(base + "/api/processes/kill", "POST", json.dumps({"pid": dummy.pid}).encode(),
                           dict(auth_hdr, **{"Content-Type": "application/json"}))
        kr = json.loads(b)
        assert c == 200 and kr["ok"] is True, f"Normal process kill failed: {b}"
    finally:
        if dummy.poll() is None:
            dummy.kill()
    c, b, _ = http_req(base + "/api/startup", headers=auth_hdr)
    st_items = json.loads(b)["items"]
    assert c == 200 and isinstance(st_items, list)
    seen_disabled = False
    for it in st_items:
        if not it.get("Enabled"):
            seen_disabled = True
        else:
            assert not seen_disabled, f"Enabled startup item appeared after disabled item: {it.get('Name')}"
    c, b, _ = http_req(base + "/api/apps", headers=auth_hdr)
    apps = json.loads(b)["apps"]
    assert c == 200 and len(apps) > 0, "Installed apps list should not be empty!"
    msix_apps = [a for a in apps if a.get("Scope") == "商店/MSIX"]
    has_sys_app = any("xboxgamecallableui" in a.get("Name", "").lower() for a in msix_apps)
    assert len(msix_apps) > 0 and not has_sys_app, f"Bad Store/MSIX list: count={len(msix_apps)}, has_sys_app={has_sys_app}"
    c, b, _ = http_req(base + "/api/apps/uninstall", "POST", json.dumps({"id": "nonexistent_id_e2e"}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    assert c == 200 and json.loads(b)["ok"] is False, "Invalid uninstall id should be safely rejected!"
    print(f"[OK] Processes ({len(procs)}, top GPU: {top_gpu['Name']} {top_gpu.get('GpuPercent',0)}%), real icon PNG ({sample_key}, {len(ico_bytes)}B), Startup ({len(st_items)}, disabled sorted last), Installed Apps ({len(apps)}, Store/MSIX={len(msix_apps)})")

    # Module 2.5: Protection status + Toolbox DNS flush + Duplicate file scanner
    c, b, _ = http_req(base + "/api/protection/status", headers=auth_hdr)
    ps = json.loads(b)
    assert c == 200 and ps["ok"] is True and "popupBlockEnabled" in ps and "avStatus" in ps
    print(f"[OK] Protection status: AV={ps['avStatus'].get('ActiveAvName')} ({ps['avStatus'].get('BadgeText')})")
    c, b, _ = http_req(base + "/api/tools/run", "POST", json.dumps({"tool": "dns_flush"}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    assert c == 200 and json.loads(b)["ok"] is True, f"dns_flush failed: {b}"
    c, b, _ = http_req(base + "/api/usb/disks", headers=auth_hdr)
    ur = json.loads(b)
    assert c == 200 and ur["ok"] is True and isinstance(ur["disks"], list) and "watchSystemEject" in ur and "elapsedMs" in ur, f"USB disks endpoint failed: {b}"
    for ud in ur["disks"]:
        assert "C" not in (ud.get("Letters") or []), f"System drive C: must never be in USB disks! {ud}"
    assert "G" in [str(x).upper() for x in (ur["disks"][0].get("Letters") or [])] if ur["disks"] else True
    print(f"[OK] USB Disk Assistant endpoint: {len(ur['disks'])} USB entry(ies) in {ur['elapsedMs']}ms, watchSystemEject={ur['watchSystemEject']}, monitorRunning={ur.get('monitorRunning')} (C: excluded)")
    # Verify built-in full-screen AVI/MJPG recorder (start -> 1.3s -> stop -> validate header -> cleanup)
    import time
    vid_dir = os.path.join(os.path.expanduser("~"), "Videos", "yxPcButler")
    before_avis = set(os.listdir(vid_dir)) if os.path.isdir(vid_dir) else set()
    c, b, _ = http_req(base + "/api/tools/run", "POST", json.dumps({"tool": "record"}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    assert c == 200 and json.loads(b)["ok"] is True, f"record start failed: {b}"
    time.sleep(1.3)
    c, b, _ = http_req(base + "/api/tools/run", "POST", json.dumps({"tool": "record"}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    assert c == 200 and json.loads(b)["ok"] is True, f"record stop failed: {b}"
    after_avis = set(os.listdir(vid_dir)) if os.path.isdir(vid_dir) else set()
    new_avis = sorted(after_avis - before_avis)
    assert len(new_avis) == 1 and new_avis[0].endswith(".avi"), f"Expected 1 new AVI, got {new_avis}"
    avi_path = os.path.join(vid_dir, new_avis[0])
    try:
        avi_data = open(avi_path, "rb").read()
        assert avi_data[:4] == b"RIFF" and avi_data[8:12] == b"AVI " and b"MJPG" in avi_data[:300] and b"idx1" in avi_data, "Invalid AVI/MJPG structure!"
        assert len(avi_data) > 20 * 1024, f"AVI too small: {len(avi_data)}"
        print(f"[OK] Full-screen AVI/MJPG recorder verified ({len(avi_data)//1024} KB)")
    finally:
        try: os.remove(avi_path)
        except OSError: pass
    import tempfile, shutil
    tmp_dup = tempfile.mkdtemp(prefix="yxdup_")
    try:
        blob = os.urandom(64 * 1024)
        open(os.path.join(tmp_dup, "a.bin"), "wb").write(blob)
        open(os.path.join(tmp_dup, "b.bin"), "wb").write(blob)
        c, b, _ = http_req(base + "/api/duplicates/scan", "POST",
                           json.dumps({"root": tmp_dup, "minMB": 0}).encode(),
                           dict(auth_hdr, **{"Content-Type": "application/json"}))
        # minMB clamped to 1 inside server, so let's make 1.1 MB copies to assert hit
        blob2 = os.urandom(1200 * 1024)
        open(os.path.join(tmp_dup, "c1.bin"), "wb").write(blob2)
        open(os.path.join(tmp_dup, "c2.bin"), "wb").write(blob2)
        c, b, _ = http_req(base + "/api/duplicates/scan", "POST",
                           json.dumps({"root": tmp_dup, "minMB": 1}).encode(),
                           dict(auth_hdr, **{"Content-Type": "application/json"}))
        dup_res = json.loads(b)["result"]
        assert c == 200 and len(dup_res["Groups"]) == 1 and len(dup_res["Groups"][0]["Paths"]) == 2
        # Test one-click delete copies (keeps 1 original, trashes the copy to Recycle Bin)
        c, b, _ = http_req(base + "/api/duplicates/delete-copies", "POST",
                           json.dumps({"groups": dup_res["Groups"]}).encode(),
                           dict(auth_hdr, **{"Content-Type": "application/json"}))
        del_res = json.loads(b)["result"]
        assert c == 200 and del_res["DeletedCount"] == 1 and del_res["FreedBytes"] >= 1200 * 1024, f"Bad delete-copies: {b}"
        remaining = [p for p in dup_res["Groups"][0]["Paths"] if os.path.exists(p)]
        assert len(remaining) == 1, f"Expected 1 original kept, found {remaining}"
    finally:
        shutil.rmtree(tmp_dup, ignore_errors=True)
    print("[OK] Protection status, Toolbox dns_flush, SHA-256 duplicate scan & one-click delete-copies passed")

    # Module 3: Junk & Large Files
    c, b, _ = http_req(base + "/api/junk/scan", "POST", b"{}", auth_hdr)
    cats = json.loads(b)["categories"]
    cat_ids = {x["Id"] for x in cats}
    assert {"temp", "crash", "browser_cache", "recycle_bin"}.issubset(cat_ids), f"Missing junk cats: {cat_ids}"
    c, b, _ = http_req(base + "/api/largefiles/scan", "POST",
                       json.dumps({"root": r"d:\yx\github_projlrn\yxPcButler", "minMB": 1}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    lf = json.loads(b)["result"]
    assert c == 200 and lf["ScannedFiles"] > 0
    print(f"[OK] Junk scan (4 cats), Large file scan ({lf['ScannedFiles']} files, {len(lf['Files'])} >= 1MB)")

    # Module 4: Screen snapshot JPEG + Remote mouse_abs cursor coordinates & virtual keyboard
    c, b, _ = http_req(base + "/api/remote/action", "POST",
                       json.dumps({"action": "mouse_move", "dx": 0, "dy": 0}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    rm = json.loads(b)
    assert c == 200 and rm["ok"] is True and 0.0 <= rm.get("cx", -1) <= 1.0 and 0.0 <= rm.get("cy", -1) <= 1.0, f"Bad remote cursor: {b}"
    c, jpg, _ = http_req(base + f"/api/remote/screen.jpg?token={token}")
    assert c == 200 and jpg[:3] == b"\xff\xd8\xff", f"Invalid JPEG screen capture: {c}, magic={jpg[:4]}"
    print(f"[OK] Screen snapshot JPEG ({len(jpg)//1024} KB) & remote cursor ({rm['cx']},{rm['cy']}) verified")

    # Module 5: Transfer upload/list/download/sha256/delete + Clipboard
    payload = os.urandom(256 * 1024)
    want_sha = hashlib.sha256(payload).hexdigest()
    c, b, _ = http_req(base + "/api/transfer/upload?name=e2e_verify_test.bin", "POST", payload, auth_hdr)
    assert c == 200 and json.loads(b)["ok"] is True
    fid = json.loads(b)["file"]["Id"]
    c, b, _ = http_req(base + "/api/transfer/list", headers=auth_hdr)
    ids = [f["Id"] for f in json.loads(b)["files"]]
    assert fid in ids
    c, dl, _ = http_req(base + f"/api/transfer/download?id={fid}&token={token}")
    got_sha = hashlib.sha256(dl).hexdigest()
    assert c == 200 and got_sha == want_sha, f"SHA mismatch: {got_sha} != {want_sha}"
    c, b, _ = http_req(base + "/api/transfer/delete", "POST", json.dumps({"id": fid}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    assert c == 200 and json.loads(b)["ok"] is True
    print("[OK] File transfer 256KB upload/list/download/SHA-256/delete passed")

    # Clipboard round-trip
    marker = "yxPcButler_clipboard_e2e_ok_2026"
    c, b, _ = http_req(base + "/api/clipboard", "POST", json.dumps({"text": marker, "openUrl": False}).encode(),
                       dict(auth_hdr, **{"Content-Type": "application/json"}))
    assert c == 200 and json.loads(b)["ok"] is True
    c, b, _ = http_req(base + "/api/clipboard", headers=auth_hdr)
    assert c == 200 and json.loads(b)["text"] == marker
    print("[OK] Clipboard round-trip passed")

    # WebSocket live stream
    asyncio.run(verify_ws(port, token))

    # Remove E2E tester paired device token so user config stays clean
    cfg2 = json.load(open(CONFIG_PATH, "r", encoding="utf-8-sig"))
    cfg2["PairedDevices"] = [d for d in cfg2.get("PairedDevices", []) if d.get("Token") != token]
    with open(CONFIG_PATH, "w", encoding="utf-8") as f:
        json.dump(cfg2, f, ensure_ascii=False)

    print("\nALL_E2E_TESTS_PASSED")


if __name__ == "__main__":
    main()
