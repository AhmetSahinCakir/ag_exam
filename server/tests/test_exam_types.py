"""The two kinds of exam: network (Packet Tracer, .pka) and Python (VS Code, .py)."""

from __future__ import annotations

import json
import os
import time

from conftest import EXAM_BYTES, PANEL, Env, write_config

from sinav.config import load_config
from sinav.store import ENDED, RUNNING, WAITING, Store

PY_EXAM = "def topla(a, b):\n    # TODO: tamamlayın\n    pass\n".encode()
CISCO_PATTERNS = ["C:\\Program Files\\Cisco Packet Tracer*\\", "C:\\Program Files (x86)\\Cisco Packet Tracer*\\"]


def choose(env: Env, kind: str):
    return env.panel.post("/panel/api/exam-type", headers=PANEL, json={"type": kind})


def start_python(env: Env, data: bytes = PY_EXAM, name: str = "vize.py") -> None:
    assert choose(env, "python").status_code == 200
    assert env.choose_folder().status_code == 200
    assert env.upload_exam(data, name).status_code == 200
    assert env.panel.post("/panel/api/start", headers=PANEL).status_code == 200


def test_network_exam_is_the_kind_until_another_is_chosen(env: Env):
    snap = env.store.snapshot()
    assert snap["exam"]["type"] == "cisco"
    assert [(t["key"], t["title"], t["program"]) for t in snap["exam_types"]] == [
        ("cisco", "Ağ sınavı", "Cisco Packet Tracer"), ("python", "Python sınavı", "Visual Studio Code")]
    assert env.cfg.policy.patterns == CISCO_PATTERNS

    _, body = env.login()
    exam = body["settings"]["exam"]
    assert exam["type"] == "cisco" and exam["app"] == "Packet Tracer" and exam["extensions"] == [".pka"]
    assert exam["file_name"] == "sinav.pka" and "Cisco hesabınızla" in exam["wait_hint"]
    assert body["allowlist"]["version"] == body["allowlist_version"]


def test_one_choice_brings_the_program_and_the_file_type_of_a_python_exam(env: Env):
    client, body = env.login()
    before = body["allowlist_version"]

    response = choose(env, "python")
    assert response.status_code == 200 and response.json() == {"type": "python", "removed_file": ""}
    assert env.store.snapshot()["exam"]["type"] == "python"
    assert env.cfg.policy.patterns == ["**\\Code.exe"]
    assert env.store.events[-1].message == "Sınav türü: Python sınavı (Visual Studio Code)"

    # A student program that was already waiting learns it with its next heartbeat.
    beat = client.post("/api/heartbeat", json={}).json()
    assert beat["allowlist_version"] != before
    config = client.get("/api/config").json()
    assert config["allowlist"]["version"] == beat["allowlist_version"]
    assert config["allowlist"]["patterns"] == ["**\\Code.exe"]
    exam = config["settings"]["exam"]
    assert exam["type"] == "python" and exam["app"] == "VS Code" and exam["app_in"] == "VS Code'da"
    assert exam["extensions"] == [".py", ".ipynb"] and exam["file_name"] == "sinav.py"
    assert exam["file_label"] == "Python dosyası"

    # The exam file is of the file type of this kind.
    env.choose_folder()
    # The file of the other kind: most likely the kind was not chosen yet, and the answer says so.
    refused = env.upload_exam(EXAM_BYTES, "sinav1.pka")
    assert refused.status_code == 400
    assert refused.json()["error"] == ("“sinav1.pka” bir Ağ sınavı dosyası. "
                                       "Önce sınav türünü “Ağ sınavı” olarak seçin.")
    refused = env.upload_exam(b"notlar", "sorular.docx")
    assert refused.json()["error"] == "Python sınavı için yalnızca .py ya da .ipynb uzantılı dosyalar kabul edilir."
    assert env.store.exam_file is None
    start = env.panel.post("/panel/api/start", headers=PANEL)
    assert start.status_code == 409 and "(.py ya da .ipynb)" in start.json()["error"]
    assert env.upload_exam(PY_EXAM, "Vize Soru.PY").status_code == 200
    assert env.store.exam_file_path.name == "sinav.py" and env.store.exam_file_path.read_bytes() == PY_EXAM

    # A notebook instead: the student programs are told the new file name, the old file is gone.
    version = client.post("/api/heartbeat", json={}).json()["allowlist_version"]
    assert env.upload_exam(b'{"cells": []}', "vize.ipynb").status_code == 200
    assert env.store.exam_file_path.name == "sinav.ipynb"
    assert not (env.store.exam_file_path.parent / "sinav.py").exists()
    assert client.post("/api/heartbeat", json={}).json()["allowlist_version"] != version
    assert client.get("/api/config").json()["settings"]["exam"]["file_name"] == "sinav.ipynb"


def test_python_exam_from_download_to_submission(env: Env):
    client, _ = env.login()
    other, _ = env.login(numara="2021000002", ad="Can", soyad="Er", mac="AA:BB:CC:00:00:02", ip="192.168.1.51")
    start_python(env)
    assert env.store.state == RUNNING

    download = client.get("/api/exam-file")
    assert download.status_code == 200 and download.content == PY_EXAM
    assert 'filename="sinav.py"' in download.headers["content-disposition"]

    # Only this kind's files are taken.
    refused = env.submit(client, EXAM_BYTES, "sinav.pka")
    assert refused.status_code == 400 and ".py ya da .ipynb" in refused.json()["error"]

    # Stored under the student's name with the extension it was handed in with. A solution is
    # many times the size of the file that was shared: for a text file that is not a warning.
    solution = PY_EXAM + b"\n" + b"print(topla(2, 3))\n" * 200
    assert len(solution) > 5 * len(PY_EXAM)
    done = env.submit(client, solution, "sinav.py", original_name="çözüm.py")
    assert done.status_code == 200 and done.json()["filename"] == "2021000001_AliVeli.py"
    assert (env.submissions / "2021000001_AliVeli.py").read_bytes() == solution
    assert not env.alerts("suspicious_size")
    again = env.submit(client, solution + b"# son\n", "sinav.py")
    assert again.json()["filename"] == "2021000001_AliVeli_v2.py"

    # A notebook is stored as a notebook.
    notebook = env.submit(other, b'{"cells": [1]}', "sinav.ipynb")
    assert notebook.status_code == 200 and notebook.json()["filename"] == "2021000002_CanEr.ipynb"

    # The file that was shared, handed in untouched, is still noticed.
    third, _ = env.login(numara="2021000003", ad="Ece", soyad="Su", mac="AA:BB:CC:00:00:03", ip="192.168.1.52")
    env.submit(third, PY_EXAM, "sinav.py")
    assert [a["numara"] for a in env.alerts("unchanged_submission")] == ["2021000003"]


def test_file_put_into_the_folder_by_hand_in_a_python_exam(env: Env):
    env.login()
    start_python(env)
    old = time.time() - 10
    by_hand = env.submissions / "2021000001_usbden.py"
    by_hand.write_bytes(b"print('usb')\n")
    # A Packet Tracer file in the folder of a Python exam is nobody's submission.
    stray = env.submissions / "2021000001_baska.pka"
    stray.write_bytes(EXAM_BYTES)
    for path in (by_hand, stray):
        os.utime(path, (old, old))
    env.store.check_submission_folder()
    env.store.check_submission_folder()
    st = env.snapshot_student("2021000001")
    assert st["status"] == "done" and st["submission"]["filename"] == "2021000001_usbden.py"
    assert st["submission_count"] == 1


def test_warnings_name_the_program_of_the_exam(env: Env):
    client, _ = env.login()
    start_python(env)
    client.post("/api/event", json={"type": "enforcement_started", "details": {}, "ts": time.time()})
    client.post("/api/event", json={"type": "foreign_foreground", "ts": time.time(),
                                    "details": {"name": "chrome.exe", "seconds": 6}})
    assert env.alerts("foreign_foreground")[-1]["message"].startswith("VS Code dışında bir pencere önde: chrome.exe")


def test_each_kind_of_exam_keeps_its_own_settings(env: Env):
    # Entered while the network exam is chosen: they belong to the network exam.
    env.panel.post("/panel/api/settings", headers=PANEL,
                   json={"programs": ["putty.exe"], "quality": "low", "foreground_tolerance_s": 8,
                         "theme": "light"})
    assert env.cfg.policy.patterns == CISCO_PATTERNS + ["**\\putty.exe"]

    # The Python exam starts from its own defaults ...
    choose(env, "python")
    view = env.panel.get("/panel/api/settings").json()
    assert view["exam_type"] == "python"
    assert view["values"]["programs"] == [] and view["values"]["quality"] == "normal"
    assert view["values"]["foreground_tolerance_s"] == 5
    assert view["values"]["theme"] == "light"          # how the panel looks is not per kind
    assert env.cfg.policy.patterns == ["**\\Code.exe"] and env.cfg.stream_fps is None
    assert env.cfg.policy.foreground_tolerance_s == 5

    # ... and is changed on its own.
    env.panel.post("/panel/api/settings", headers=PANEL,
                   json={"programs": ["WindowsTerminal.exe"], "kill_countdown_s": 20, "theme": "light"})
    assert env.cfg.policy.patterns == ["**\\Code.exe", "**\\WindowsTerminal.exe"]
    assert env.cfg.policy.kill_countdown_s == 20
    assert env.store.user_settings == {
        "exam_type": "python", "theme": "light",
        "types": {"cisco": {"programs": ["putty.exe"], "quality": "low", "foreground_tolerance_s": 8},
                  "python": {"programs": ["WindowsTerminal.exe"], "kill_countdown_s": 20}},
    }

    # Choosing the network exam again brings back what was set for it.
    choose(env, "cisco")
    assert env.cfg.policy.patterns == CISCO_PATTERNS + ["**\\putty.exe"]
    assert (env.cfg.policy.foreground_tolerance_s, env.cfg.policy.kill_countdown_s) == (8, 10)
    assert env.cfg.stream_fps == 3
    view = env.panel.get("/panel/api/settings").json()
    assert view["exam_type"] == "cisco" and view["values"]["programs"] == ["putty.exe"]
    by_key = {entry["key"]: entry for entry in view["types"]}
    assert by_key["python"]["values"]["programs"] == ["WindowsTerminal.exe"]
    assert by_key["python"]["defaults"]["programs"] == [] and by_key["python"]["program"] == "Visual Studio Code"

    # The choice and both sets of settings are still there after a restart.
    choose(env, "python")
    fresh = load_config(env.cfg.path)
    restarted = Store(fresh)
    restarted.load_settings()
    assert restarted.exam_type == "python" and restarted.user_settings == env.store.user_settings
    assert fresh.policy.patterns == ["**\\Code.exe", "**\\WindowsTerminal.exe"]


def test_settings_window_saves_both_kinds_and_the_choice_at_once(env: Env):
    response = env.panel.post("/panel/api/settings", headers=PANEL, json={
        "exam_type": "python", "text_size": "small",
        "types": {"cisco": {"programs": ["putty.exe"], "quality": "normal"},
                  "python": {"programs": ["cmd.exe"], "quality": "high"}},
    })
    assert response.status_code == 200 and response.json()["exam_type"] == "python"
    assert env.store.exam_type == "python" and env.cfg.policy.patterns == ["**\\Code.exe", "**\\cmd.exe"]
    assert env.cfg.stream_width == 1600
    assert env.store.user_settings["types"] == {"cisco": {"programs": ["putty.exe"]},
                                                "python": {"programs": ["cmd.exe"], "quality": "high"}}

    # A kind that is not mentioned keeps its settings; one that is sent empty is back at its defaults.
    env.panel.post("/panel/api/settings", headers=PANEL, json={"types": {"python": {}}, "text_size": "small"})
    assert env.store.user_settings == {"exam_type": "python", "text_size": "small",
                                       "types": {"cisco": {"programs": ["putty.exe"]}}}
    assert env.cfg.policy.patterns == ["**\\Code.exe"]

    bad = env.panel.post("/panel/api/settings", headers=PANEL, json={"exam_type": "java"})
    assert bad.status_code == 422 and "Sınav türü" in bad.json()["error"]
    assert choose(env, "java").status_code == 422 and env.store.exam_type == "python"


def test_settings_written_before_the_kinds_existed_belong_to_the_network_exam(tmp_path):
    cfg = load_config(write_config(tmp_path))
    cfg.dir_data.mkdir(parents=True, exist_ok=True)
    (cfg.dir_data / "settings.json").write_text(json.dumps({
        "sinif_adi": "A-1", "ogretmen_adi": "Ada Kaya",
        "ayarlar": {"programs": ["putty.exe"], "quality": "low", "theme": "light", "disconnect_s": 20},
    }), encoding="utf-8")
    store = Store(cfg)
    store.load_settings()
    assert store.exam_type == "cisco"
    assert store.user_settings == {"theme": "light", "disconnect_s": 20,
                                   "types": {"cisco": {"programs": ["putty.exe"], "quality": "low"}}}
    assert cfg.policy.patterns == CISCO_PATTERNS + ["**\\putty.exe"] and cfg.stream_fps == 3
    store.set_exam_type("python")
    assert cfg.policy.patterns == ["**\\Code.exe"] and cfg.stream_fps is None and cfg.disconnect_s == 20


def test_kind_is_chosen_before_the_exam_and_a_file_of_the_other_kind_is_dropped(env: Env):
    env.choose_folder()
    env.upload_exam()
    stored = env.store.exam_file_path
    assert stored.exists()

    assert choose(env, "python").status_code == 200
    assert env.store.exam_file is None and not stored.exists()
    assert "Seçili sınav dosyası kaldırıldı (sinav1.pka)" in env.store.events[-1].message
    assert env.store.snapshot()["exam"]["file"] is None

    # A file that fits both ways of asking stays.
    env.upload_exam(PY_EXAM, "vize.py")
    assert choose(env, "python").status_code == 200 and env.store.exam_file["name"] == "vize.py"

    # Not while a start is planned, not once the exam has started.
    at = time.time() + 600
    assert env.panel.post("/panel/api/start", headers=PANEL, json={"start_at": at}).status_code == 200
    planned = choose(env, "cisco")
    assert planned.status_code == 409 and "planlanan başlangıcı iptal" in planned.json()["error"]
    env.panel.post("/panel/api/cancel-start", headers=PANEL)
    env.panel.post("/panel/api/start", headers=PANEL)
    assert env.store.state == RUNNING
    for body in ({"type": "cisco"},):
        running = choose(env, body["type"])
        assert running.status_code == 409 and "sınav başlamadan önce" in running.json()["error"]
    saved = env.panel.post("/panel/api/settings", headers=PANEL, json={"exam_type": "cisco"})
    assert saved.status_code == 409 and env.store.exam_type == "python"
    # The rest of the settings can still be saved during the exam.
    assert env.panel.post("/panel/api/settings", headers=PANEL,
                          json={"exam_type": "python", "programs": ["cmd.exe"]}).status_code == 200
    assert env.cfg.policy.patterns == ["**\\Code.exe", "**\\cmd.exe"]

    env.panel.post("/panel/api/end", headers=PANEL)
    assert env.store.state == ENDED and choose(env, "cisco").status_code == 409
    # The choice stays for the next exam.
    env.panel.post("/panel/api/reset", headers=PANEL)
    assert env.store.state == WAITING and env.store.exam_type == "python"
    assert choose(env, "cisco").status_code == 200


def test_student_program_that_is_too_old_cannot_take_a_python_exam(env: Env):
    # In a network exam every version logs in.
    old_client, _ = env.login(agent_version="1.0.4")
    choose(env, "python")
    # Logged in before the choice: the person at the panel is told who has to update.
    warning = env.alerts("old_agent")
    assert [a["numara"] for a in warning] == ["2021000001"]
    assert "Sınav Ajanı sürümü eski (1.0.4)" in warning[0]["message"] and "1.0.5" in warning[0]["message"]

    refused = env.student("192.168.1.51").post("/api/login", json={
        "numara": "2021000002", "ad": "Can", "soyad": "Er", "hostname": "PC-02", "mac": "AA:BB:CC:00:00:02",
        "agent_version": "1.0.4"})
    assert refused.status_code == 409
    assert "yeni sürümü gerekiyor (bilgisayarınızdaki 1.0.4, gereken 1.0.5)" in refused.json()["error"]
    assert "2021000002" not in env.store.students
    general = [a for a in env.alerts("old_agent") if a["numara"] == ""]
    assert len(general) == 1 and general[0]["message"].startswith("2021000002 Can Er giriş yapamadı")
    # Trying again does not fill the panel with the same warning.
    env.login(numara="2021000002", ad="Can", soyad="Er", mac="AA:BB:CC:00:00:02", ip="192.168.1.51",
              agent_version="1.0.4", expect=409)
    assert len([a for a in env.alerts("old_agent") if a["numara"] == ""]) == 1

    # The new program, and programs whose version is not a version (tests), log in.
    env.login(numara="2021000002", ad="Can", soyad="Er", mac="AA:BB:CC:00:00:02", ip="192.168.1.51",
              agent_version="1.0.5")
    env.login(numara="2021000003", ad="Ece", soyad="Su", mac="AA:BB:CC:00:00:03", ip="192.168.1.52",
              agent_version="1.2.0")
    env.login(numara="2021000004", ad="Efe", soyad="Ak", mac="AA:BB:CC:00:00:04", ip="192.168.1.53")


def test_python_file_is_not_taken_as_the_file_of_a_network_exam(env: Env):
    env.choose_folder()
    refused = env.upload_exam(PY_EXAM, "vize.py")
    assert refused.status_code == 400
    assert refused.json()["error"] == ("“vize.py” bir Python sınavı dosyası. "
                                       "Önce sınav türünü “Python sınavı” olarak seçin.")
    # Choosing the kind from the panel says whether a chosen file had to go.
    env.upload_exam()
    switched = choose(env, "python").json()
    assert switched == {"type": "python", "removed_file": "sinav1.pka"}
    assert choose(env, "cisco").json() == {"type": "cisco", "removed_file": ""}
    # A student cannot hand in a Python file in a network exam either.
    client, _ = env.login()
    env.start()
    refused = env.submit(client, PY_EXAM, "sinav.py")
    assert refused.status_code == 400
    assert refused.json()["error"] == "Ağ sınavı için yalnızca .pka uzantılı dosyalar kabul edilir."


def test_python_programs_can_be_set_in_the_settings_file(tmp_path):
    env = Env(tmp_path, "python_izin_listesi:\n  - '**\\Code.exe'\n  - 'C:\\Program Files\\Thonny\\'\n")
    try:
        assert env.cfg.policy.patterns == CISCO_PATTERNS
        choose(env, "python")
        assert env.cfg.policy.patterns == ["**\\Code.exe", "C:\\Program Files\\Thonny\\"]
        _, body = env.login()
        assert body["allowlist"]["patterns"] == ["**\\Code.exe", "C:\\Program Files\\Thonny\\"]
    finally:
        env.close()
