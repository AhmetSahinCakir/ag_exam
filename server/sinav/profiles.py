"""The kinds of exam the system knows ("Sınav türü" in the panel).

A kind decides, with one choice in the panel:

* which program is always allowed (Packet Tracer / Visual Studio Code),
* which files are shared and handed in (.pka / .py),
* how the student program names things on the student's screen.

What a person changes on top of that (more allowed programs, picture quality, waiting times) is
kept per kind: see usersettings.py.
"""

from __future__ import annotations

from dataclasses import dataclass
from typing import Any

CISCO = "cisco"
PYTHON = "python"
DEFAULT = CISCO


@dataclass(frozen=True)
class Profile:
    key: str
    title: str                  # the choice in the panel: "Ağ sınavı"
    short: str                  # on a small button, beside "Python": "Cisco"
    program: str                # the program of this exam, in full: "Cisco Packet Tracer"
    app: str                    # the same, as it is named in messages: "Packet Tracer"
    app_in: str                 # "Packet Tracer'da" (Turkish suffix; cannot be derived safely)
    extensions: tuple[str, ...]  # exam file and submissions; the first is the usual one
    file_label: str             # file windows on the student's computer
    wait_hint: str              # shown to the student while waiting for the exam to start
    open_hint: str              # shown after the exam file was downloaded
    # A file of this kind cannot be read here, but a very different size usually means that the
    # wrong file was handed in. Useless for text files, which grow with every line.
    size_check: bool
    # The oldest student program that can take this kind of exam (None: every version).
    min_agent: tuple[int, int, int] | None = None
    # File names of the program of this exam, where it is one of the programs the panel offers
    # under "Program ekle": shown there as always allowed.
    program_files: tuple[str, ...] = ()
    # One sentence for the settings window, after "yalnızca ... açık kalabilir".
    note: str = ""

    @property
    def extension_text(self) -> str:
        """".pka", or ".py ya da .ipynb"."""
        return " ya da ".join(self.extensions)

    def accepts(self, filename: str) -> bool:
        return filename.lower().endswith(self.extensions)

    def extension_of(self, filename: str) -> str:
        """The (lower case) extension the file is stored under; the usual one when unknown."""
        lower = filename.lower()
        return next((ext for ext in self.extensions if lower.endswith(ext)), self.extensions[0])

    def to_agent(self, exam_file_name: str = "") -> dict[str, Any]:
        """What the student program needs to know about this kind of exam."""
        ext = self.extension_of(exam_file_name) if exam_file_name else self.extensions[0]
        return {
            "type": self.key,
            "app": self.app,
            "app_in": self.app_in,
            "extensions": list(self.extensions),
            "file_label": self.file_label,
            "file_name": "sinav" + ext,
            "wait_hint": self.wait_hint,
            "open_hint": self.open_hint,
        }

    def to_panel(self) -> dict[str, Any]:
        return {
            "key": self.key,
            "title": self.title,
            "short": self.short,
            "program": self.program,
            "app": self.app,
            "extensions": list(self.extensions),
            "program_files": list(self.program_files),
            "note": self.note,
        }


PROFILES: dict[str, Profile] = {
    CISCO: Profile(
        key=CISCO,
        title="Ağ sınavı",
        short="Cisco",
        program="Cisco Packet Tracer",
        app="Packet Tracer",
        app_in="Packet Tracer'da",
        extensions=(".pka",),
        file_label="Packet Tracer etkinliği",
        wait_hint="Bu sırada Packet Tracer'ı açıp Cisco hesabınızla giriş yapın ve “Keep me logged in” "
                  "seçeneğini işaretleyin.",
        open_hint="Packet Tracer'da File → Open ile açabilirsiniz.",
        size_check=True,
    ),
    PYTHON: Profile(
        key=PYTHON,
        title="Python sınavı",
        short="Python",
        program="Visual Studio Code",
        app="VS Code",
        app_in="VS Code'da",
        extensions=(".py", ".ipynb"),
        file_label="Python dosyası",
        wait_hint="Bu sırada Visual Studio Code'u açın.",
        open_hint="VS Code'da Ctrl+O ile açabilirsiniz.",
        size_check=False,
        min_agent=(1, 0, 5),
        program_files=("Code.exe",),
        note="Python, VS Code'un içindeki terminalde çalıştığı için ayrıca eklenmez.",
    ),
}

ORDER = (CISCO, PYTHON)


def get(key: Any) -> Profile:
    return PROFILES.get(str(key or ""), PROFILES[DEFAULT])


def parse_version(text: str) -> tuple[int, int, int] | None:
    """"1.0.4" -> (1, 0, 4). None when the text is not a version (a test program, "")."""
    parts = str(text or "").strip().split(".")
    if not 2 <= len(parts) <= 4 or not all(part.isdigit() for part in parts):
        return None
    numbers = [int(part) for part in parts[:3]]
    while len(numbers) < 3:
        numbers.append(0)
    return (numbers[0], numbers[1], numbers[2])


def too_old(profile: Profile, agent_version: str) -> bool:
    """True when this student program is known to be too old for this kind of exam."""
    if profile.min_agent is None:
        return False
    version = parse_version(agent_version)
    return version is not None and version < profile.min_agent
