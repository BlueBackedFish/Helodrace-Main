#!/usr/bin/env python3
"""
Helodrace Storyline Studio — Local Web Server (http://127.0.0.1:8770)

Live-parses all QuestlineDef / QuestScriptDef / Keyed / DefInjected / C# FrontierProgram
definitions plus Docs/*.md lore files, merges them with editable story_data.json
(causal events, plot threads, era timeline, corporations), and serves an interactive
web workspace.
"""

from __future__ import annotations

import json
import re
import sys
import xml.etree.ElementTree as ET
from collections import defaultdict
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlparse

STUDIO_DIR = Path(__file__).resolve().parent
REPO_ROOT = STUDIO_DIR.parent.parent
DEFS_DIR = REPO_ROOT / "Defs"
LANG_EN = REPO_ROOT / "Languages" / "English"
LANG_KO = REPO_ROOT / "Languages" / "Korean (한국어)"
DOCS_DIR = REPO_ROOT / "Docs"
FP_CS = REPO_ROOT / "Source" / "Helodrace" / "Questlines" / "FrontierSettlementProgram.cs"
STORY_DATA_PATH = STUDIO_DIR / "story_data.json"
INDEX_HTML_PATH = STUDIO_DIR / "index.html"

HOST = "127.0.0.1"
PORT = 8770

DOC_NAMES_KO = {
    "HD_ResearchDoc_Tactical": "전술 연구 문서",
    "HD_ResearchDoc_Ordnance": "화기 연구 문서",
    "HD_ResearchDoc_Mechanical": "기계 연구 문서",
    "HD_ResearchDoc_Electronics": "전자 연구 문서",
    "HD_ResearchDoc_Chemistry": "화학 연구 문서",
}


def parse_xml(path: Path) -> ET.Element | None:
    try:
        return ET.parse(path).getroot()
    except Exception:
        return None


def load_keyed(lang_dir: Path) -> dict[str, str]:
    out: dict[str, str] = {}
    keyed_dir = lang_dir / "Keyed"
    if not keyed_dir.exists():
        return out
    for xml_file in sorted(keyed_dir.glob("*.xml")):
        root = parse_xml(xml_file)
        if root is None:
            continue
        for child in root:
            if child.tag and child.text is not None:
                out[child.tag] = child.text.replace("\\n", "\n")
    return out


def load_definjected(lang_dir: Path, def_type: str) -> dict[str, str | list[str]]:
    out: dict[str, str | list[str]] = {}
    d = lang_dir / "DefInjected" / def_type
    if not d.exists():
        return out
    for xml_file in sorted(d.glob("*.xml")):
        root = parse_xml(xml_file)
        if root is None:
            continue
        for child in root:
            if len(child) > 0:
                out[child.tag] = [(li.text or "").replace("\\n", "\n") for li in child]
            else:
                out[child.tag] = (child.text or "").replace("\\n", "\n")
    return out


def extract_rule(rules_list: list[str], key: str) -> str:
    prefix = f"{key}->"
    for item in rules_list:
        if item.startswith(prefix):
            return item[len(prefix):].strip()
    return ""


def load_quest_scripts() -> dict[str, dict]:
    scripts: dict[str, dict] = {}
    ko_inj = load_definjected(LANG_KO, "QuestScriptDef")
    q_dir = DEFS_DIR / "Questlines"
    for xml_file in sorted(q_dir.glob("*_Quests.xml")):
        root = parse_xml(xml_file)
        if root is None:
            continue
        for q in root.findall("QuestScriptDef"):
            def_name = q.findtext("defName", "").strip()
            if not def_name:
                continue
            name_rules = [(li.text or "").replace("\\n", "\n") for li in q.findall("./questNameRules/rulesStrings/li")]
            desc_rules = [(li.text or "").replace("\\n", "\n") for li in q.findall("./questDescriptionRules/rulesStrings/li")]
            en_name = extract_rule(name_rules, "questName")
            en_desc = extract_rule(desc_rules, "questDescription")
            ko_name_rules = ko_inj.get(f"{def_name}.questNameRules.rulesStrings", [])
            ko_desc_rules = ko_inj.get(f"{def_name}.questDescriptionRules.rulesStrings", [])
            ko_name = extract_rule(ko_name_rules, "questName") if isinstance(ko_name_rules, list) else ""
            ko_desc = extract_rule(ko_desc_rules, "questDescription") if isinstance(ko_desc_rules, list) else ""

            root_el = q.find("root")
            en_obj = root_el.findtext("objective", "").strip() if root_el is not None else ""
            ko_obj = str(ko_inj.get(f"{def_name}.root.objective", "")).strip()
            reward_silver = int(root_el.findtext("rewardSilver", "0") or 0) if root_el is not None else 0
            reward_docs: dict[str, int] = {}
            if root_el is not None:
                ri = root_el.find("rewardItems")
                if ri is not None:
                    for item in ri:
                        if item.tag.startswith("HD_ResearchDoc_"):
                            reward_docs[item.tag] = int(item.text or "0")

            scripts[def_name] = {
                "defName": def_name,
                "enName": en_name,
                "koName": ko_name or en_name,
                "enDesc": en_desc,
                "koDesc": ko_desc or en_desc,
                "enObjective": en_obj,
                "koObjective": ko_obj or en_obj,
                "rewardSilver": reward_silver,
                "rewardDocs": reward_docs,
                "sourceFile": xml_file.name,
            }
    return scripts


def parse_frontier_program_steps(keyed_en: dict[str, str], keyed_ko: dict[str, str], scripts: dict[str, dict]) -> list[dict]:
    if not FP_CS.exists():
        return []
    src = FP_CS.read_text(encoding="utf-8")
    pattern = re.compile(
        r'new FrontierProgramStep\(FrontierProgramStage\.(\w+),\s*FrontierProgramPhase\.(\w+),\s*(null|"([^"]+)"),?'
        r'(?:\s*(null|"([^"]+)"),\s*(\d+))?(.*?)\)',
        re.S,
    )
    steps: list[dict] = []
    for m in pattern.finditer(src):
        stage, phase, _, quest_def, _, doc_def, doc_count, rest = m.groups()
        unlocks = re.findall(r"TelegraphCompany\.(\w+)", rest or "")
        reward_docs = {doc_def: int(doc_count)} if doc_def and doc_count else {}
        q_std = scripts.get(quest_def or "", {})
        q_vet = scripts.get(f"{quest_def}_Veterans" if quest_def else "", {})
        steps.append({
            "id": stage,
            "phase": phase,
            "koLabel": keyed_ko.get(f"HD_Questline_FP_{stage}_Label", stage),
            "enLabel": keyed_en.get(f"HD_Questline_FP_{stage}_Label", stage),
            "koDesc": keyed_ko.get(f"HD_Questline_FP_{stage}_Desc", ""),
            "enDesc": keyed_en.get(f"HD_Questline_FP_{stage}_Desc", ""),
            "questScript": quest_def or "",
            "koDialogue": q_std.get("koDesc", ""),
            "enDialogue": q_std.get("enDesc", ""),
            "koDialogueVet": q_vet.get("koDesc", ""),
            "enDialogueVet": q_vet.get("enDesc", ""),
            "rewardSilver": q_std.get("rewardSilver", 0),
            "rewardDocs": reward_docs,
            "unlocks": unlocks,
        })
    return steps


def load_questlines(keyed_en: dict[str, str], keyed_ko: dict[str, str], scripts: dict[str, dict]) -> list[dict]:
    ko_ql = load_definjected(LANG_KO, "Helodrace.Questlines.QuestlineDef")
    q_dir = DEFS_DIR / "Questlines"
    questlines: list[dict] = []

    for xml_file in sorted(q_dir.glob("*.xml")):
        root = parse_xml(xml_file)
        if root is None:
            continue
        for ql in root.findall("Helodrace.Questlines.QuestlineDef"):
            def_name = ql.findtext("defName", "").strip()
            if not def_name:
                continue
            en_label = ql.findtext("label", def_name).strip()
            ko_label = str(ko_ql.get(f"{def_name}.label", en_label)).strip()
            en_desc = ql.findtext("description", "").strip()
            ko_desc = str(ko_ql.get(f"{def_name}.description", en_desc)).strip()
            category = ql.findtext("category", "Economy").strip()
            graph_col = int(ql.findtext("graphColumn", "0") or 0)
            graph_row = int(ql.findtext("graphRow", "0") or 0)
            order = int(ql.findtext("order", "0") or 0)
            bridge_id = ql.findtext("bridgeId", "").strip()

            step_links = []
            for sl in ql.findall("./stepLinks/li"):
                step_links.append({
                    "step": sl.findtext("step", "").strip(),
                    "questline": sl.findtext("questline", "").strip(),
                    "linkedStep": sl.findtext("linkedStep", "").strip(),
                })

            req_steps = []
            for rs in ql.findall("./requiredCompletedSteps/li"):
                req_steps.append({
                    "questline": rs.findtext("questline", "").strip(),
                    "step": rs.findtext("step", "").strip(),
                })

            steps: list[dict] = []
            sublines: list[dict] = []

            if bridge_id == "__FRONTIER_PROGRAM__":
                steps = parse_frontier_program_steps(keyed_en, keyed_ko, scripts)
            elif bridge_id == "__HIGH_CONTACT__":
                sublines = [
                    {"id": "Low", "label": "헤로드 상업조합 루트 (3단계)", "steps": [
                        {"id": "Low1", "koLabel": "오래된 거래처", "enLabel": "Old Trading Partner", "koDesc": "상업조합 교역 담당자 접촉", "enDesc": "", "rewardDocs": {}},
                        {"id": "Low2", "koLabel": "실종자", "enLabel": "The Missing", "koDesc": "실종된 담당자 추적 및 갱단 은신처 조사", "enDesc": "", "rewardDocs": {}},
                        {"id": "Low3", "koLabel": "거래 개시", "enLabel": "Opening Trade", "koDesc": "베세니카 인트라넷 자격 취득", "enDesc": "", "rewardDocs": {}},
                    ]},
                    {"id": "Empire", "label": "제국 루트 (3단계)", "steps": [
                        {"id": "Emp1", "koLabel": "목격 보고", "enLabel": "Sighting Report", "koDesc": "제국 정보부 연락관 접촉", "enDesc": "", "rewardDocs": {}},
                        {"id": "Emp2", "koLabel": "비공식 거래", "enLabel": "Off the Books", "koDesc": "제국 측 비공식 조건 이행", "enDesc": "", "rewardDocs": {}},
                        {"id": "Emp3", "koLabel": "입국 심사", "enLabel": "Border Clearance", "koDesc": "프로비던스 주 인트라넷 개방", "enDesc": "", "rewardDocs": {}},
                    ]},
                    {"id": "Union", "label": "외지인 연합 루트 (4단계)", "steps": [
                        {"id": "Uni1", "koLabel": "공동 투자", "enLabel": "Joint Venture", "koDesc": "외지인 연합 출자자 접촉", "enDesc": "", "rewardDocs": {}},
                        {"id": "Uni2", "koLabel": "도청 · 중계망", "enLabel": "Wiretap & Relay", "koDesc": "비공식 중계망 구축", "enDesc": "", "rewardDocs": {}},
                        {"id": "Uni3", "koLabel": "교역 협력", "enLabel": "Trade Cooperation", "koDesc": "베세니카 인트라넷 접속 확보", "enDesc": "", "rewardDocs": {}},
                    ]},
                ]
            else:
                for idx, st in enumerate(ql.findall("./steps/li")):
                    sid = st.findtext("id", f"step_{idx}").strip()
                    s_en = st.findtext("label", sid).strip()
                    s_ko = str(ko_ql.get(f"{def_name}.steps.{idx}.label", s_en)).strip()
                    d_en = st.findtext("description", "").strip()
                    d_ko = str(ko_ql.get(f"{def_name}.steps.{idx}.description", d_en)).strip()
                    qs_name = st.findtext("questScript", "").strip()
                    q_info = scripts.get(qs_name, {})
                    steps.append({
                        "id": sid,
                        "phase": "Linear",
                        "koLabel": s_ko,
                        "enLabel": s_en,
                        "koDesc": d_ko,
                        "enDesc": d_en,
                        "questScript": qs_name,
                        "koDialogue": q_info.get("koDesc", ""),
                        "enDialogue": q_info.get("enDesc", ""),
                        "koObjective": q_info.get("koObjective", ""),
                        "enObjective": q_info.get("enObjective", ""),
                        "rewardSilver": q_info.get("rewardSilver", 0),
                        "rewardDocs": q_info.get("rewardDocs", {}),
                    })

                for sidx, sub in enumerate(ql.findall("./subLines/li")):
                    sub_id = sub.findtext("id", f"sub_{sidx}").strip()
                    sub_en = sub.findtext("label", sub_id).strip()
                    sub_ko = str(ko_ql.get(f"{def_name}.subLines.{sidx}.label", sub_en)).strip()
                    sub_steps = []
                    for stidx, st in enumerate(sub.findall("./steps/li")):
                        sid = st.findtext("id", f"s_{stidx}").strip()
                        s_en = st.findtext("label", sid).strip()
                        s_ko = str(ko_ql.get(f"{def_name}.subLines.{sidx}.steps.{stidx}.label", s_en)).strip()
                        d_en = st.findtext("description", "").strip()
                        d_ko = str(ko_ql.get(f"{def_name}.subLines.{sidx}.steps.{stidx}.description", d_en)).strip()
                        intro_en = st.findtext("introText", "").strip()
                        intro_ko = str(ko_ql.get(f"{def_name}.subLines.{sidx}.steps.{stidx}.introText", intro_en)).strip()
                        qs_name = st.findtext("questScript", "").strip()
                        q_info = scripts.get(qs_name, {})
                        sub_steps.append({
                            "id": sid,
                            "koLabel": s_ko,
                            "enLabel": s_en,
                            "koDesc": d_ko,
                            "enDesc": d_en,
                            "introKo": intro_ko,
                            "introEn": intro_en,
                            "questScript": qs_name,
                            "koDialogue": q_info.get("koDesc", ""),
                            "enDialogue": q_info.get("enDesc", ""),
                            "rewardSilver": q_info.get("rewardSilver", 0),
                            "rewardDocs": q_info.get("rewardDocs", {}),
                        })
                    sublines.append({
                        "id": sub_id,
                        "label": sub_ko,
                        "enLabel": sub_en,
                        "steps": sub_steps,
                    })

            questlines.append({
                "defName": def_name,
                "koLabel": ko_label,
                "enLabel": en_label,
                "koDesc": ko_desc,
                "enDesc": en_desc,
                "category": category,
                "graphColumn": graph_col,
                "graphRow": graph_row,
                "order": order,
                "bridgeId": bridge_id,
                "stepLinks": step_links,
                "requiredCompletedSteps": req_steps,
                "steps": steps,
                "subLines": sublines,
                "sourceFile": xml_file.name,
            })

    questlines.sort(key=lambda x: (x["graphColumn"], x["graphRow"], x["order"]))
    return questlines


def compute_research_tally(questlines: list[dict]) -> dict:
    by_doc: dict[str, int] = defaultdict(int)
    total_docs = 0
    for ql in questlines:
        for st in ql.get("steps", []):
            for d, cnt in st.get("rewardDocs", {}).items():
                by_doc[d] += cnt
                total_docs += cnt
        for sub in ql.get("subLines", []):
            for st in sub.get("steps", []):
                for d, cnt in st.get("rewardDocs", {}).items():
                    by_doc[d] += cnt
                    total_docs += cnt
    return {
        "totalDocs": total_docs,
        "totalPoints": total_docs * 350,
        "byCategory": [
            {"defName": k, "label": DOC_NAMES_KO.get(k, k), "count": by_doc[k], "points": by_doc[k] * 350}
            for k in DOC_NAMES_KO
        ],
    }


def load_docs() -> list[dict]:
    docs = []
    if DOCS_DIR.exists():
        for md in sorted(DOCS_DIR.glob("*.md")):
            try:
                content = md.read_text(encoding="utf-8")
                docs.append({
                    "name": md.name,
                    "title": md.stem.replace("_", " "),
                    "size": len(content),
                    "content": content,
                })
            except Exception:
                pass
    return docs


def load_story_data() -> dict:
    if STORY_DATA_PATH.exists():
        return json.loads(STORY_DATA_PATH.read_text(encoding="utf-8"))
    return {"eras": [], "events": [], "links": [], "companies": [], "highCharacterPool": []}


def build_workspace_payload() -> dict:
    keyed_en = load_keyed(LANG_EN)
    keyed_ko = load_keyed(LANG_KO)
    scripts = load_quest_scripts()
    questlines = load_questlines(keyed_en, keyed_ko, scripts)
    story = load_story_data()
    docs = load_docs()
    tally = compute_research_tally(questlines)
    return {
        "questlines": questlines,
        "story": story,
        "docs": docs,
        "researchTally": tally,
        "docNamesKo": DOC_NAMES_KO,
    }


class StorylineHandler(BaseHTTPRequestHandler):
    def _send_json(self, data: dict, status: int = 200) -> None:
        raw = json.dumps(data, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(raw)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(raw)

    def _send_html(self, html: str) -> None:
        raw = html.encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(raw)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self) -> None:
        path = urlparse(self.path).path
        if path in ("/", "/index.html"):
            self._send_html(INDEX_HTML_PATH.read_text(encoding="utf-8"))
        elif path == "/api/workspace":
            self._send_json(build_workspace_payload())
        else:
            self.send_error(404, "Not found")

    def do_POST(self) -> None:
        path = urlparse(self.path).path
        if path == "/api/story":
            length = int(self.headers.get("Content-Length", "0"))
            body = self.rfile.read(length).decode("utf-8")
            try:
                data = json.loads(body)
                STORY_DATA_PATH.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
                self._send_json({"ok": True})
            except Exception as e:
                self._send_json({"ok": False, "error": str(e)}, status=400)
        else:
            self.send_error(404, "Not found")

    def log_message(self, fmt: str, *args) -> None:
        # Keep console output clean
        pass


def main() -> None:
    port = PORT
    if len(sys.argv) > 1:
        try:
            port = int(sys.argv[1])
        except ValueError:
            pass
    server = ThreadingHTTPServer((HOST, port), StorylineHandler)
    print(f"Helodrace Storyline Studio running at http://{HOST}:{port}")
    print("Press Ctrl+C to stop.")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\nStopped.")
        server.server_close()


if __name__ == "__main__":
    main()
