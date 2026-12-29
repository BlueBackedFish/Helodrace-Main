#!/usr/bin/env python3
"""
Helodrace Questline Flow & Text Exporter
Reads live Defs, Korean DefInjected, Keyed XMLs, and FrontierSettlementProgram.cs
to generate Docs/퀘스트라인_전체_정리.md with Mermaid diagrams, reward summaries,
full KO/EN dialogue, and basic integrity checks.
"""

from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from collections import defaultdict
from dataclasses import dataclass, field
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEFS_DIR = ROOT / "Defs"
KO_DEFINJECTED = ROOT / "Languages" / "Korean (한국어)" / "DefInjected"
EN_KEYED = ROOT / "Languages" / "English" / "Keyed"
KO_KEYED = ROOT / "Languages" / "Korean (한국어)" / "Keyed"
FP_CS = ROOT / "Source" / "Helodrace" / "Questlines" / "FrontierSettlementProgram.cs"
OUTPUT_MD = ROOT / "Docs" / "퀘스트라인_전체_정리.md"

DOC_LABELS = {
    "HD_ResearchDoc_Mechanical": "기계·산업공학 연구 문서",
    "HD_ResearchDoc_Chemistry": "화학·의학 연구 문서",
    "HD_ResearchDoc_Electronics": "전기·전자·통신 연구 문서",
    "HD_ResearchDoc_Ordnance": "화기·병기·탄약 연구 문서",
    "HD_ResearchDoc_Tactical": "전술·방호·민사 연구 문서",
}

COMPANY_LABELS = {
    "PioneerOverseasService": "파이오니어 해외용역회사",
    "ContinentalPetroleum": "콘티넨탈 석유회사",
    "CentralHardwareSupply": "센트럴 철물상사",
    "NationalIndustrialCredit": "전국산업신용회사",
    "WhitmoreArms": "휘트모어 총포·사냥용품 회사",
    "HarringtonProtective": "해링턴 경비회사",
}


@dataclass
class QuestScriptInfo:
    def_name: str
    parent_name: str = ""
    en_name: str = ""
    ko_name: str = ""
    en_desc: str = ""
    ko_desc: str = ""
    en_objective: str = ""
    ko_objective: str = ""
    en_usage: str = ""
    ko_usage: str = ""
    reward_silver: int = 0
    reward_trust: str = ""
    reward_items: list[tuple[str, int]] = field(default_factory=list)
    meta: dict[str, str] = field(default_factory=dict)
    source_file: str = ""


@dataclass
class StepInfo:
    id: str
    en_label: str = ""
    ko_label: str = ""
    en_desc: str = ""
    ko_desc: str = ""
    en_reward: str = ""
    ko_reward: str = ""
    quest_script: str = ""
    required_companies: list[str] = field(default_factory=list)
    intro_label_en: str = ""
    intro_label_ko: str = ""
    intro_text_en: str = ""
    intro_text_ko: str = ""


@dataclass
class SubLineInfo:
    id: str
    en_label: str = ""
    ko_label: str = ""
    en_short: str = ""
    ko_short: str = ""
    steps: list[StepInfo] = field(default_factory=list)


@dataclass
class QuestlineInfo:
    def_name: str
    en_label: str = ""
    ko_label: str = ""
    en_desc: str = ""
    ko_desc: str = ""
    category: str = ""
    bridge_id: str = ""
    needs_comm: bool = False
    custom_condition: str = ""
    graph_col: int = -1
    graph_row: int = -1
    order: int = 0
    prerequisites: list[str] = field(default_factory=list)
    required_companies: list[str] = field(default_factory=list)
    required_steps: list[tuple[str, str]] = field(default_factory=list)
    step_links: list[tuple[str, str, str]] = field(default_factory=list)
    steps: list[StepInfo] = field(default_factory=list)
    sub_lines: list[SubLineInfo] = field(default_factory=list)
    final_reward_en: str = ""
    final_reward_ko: str = ""


def load_keyed(directory: Path) -> dict[str, str]:
    data: dict[str, str] = {}
    if not directory.exists():
        return data
    for xml_path in sorted(directory.glob("*.xml")):
        try:
            tree = ET.parse(xml_path)
            for child in tree.getroot():
                if child.tag:
                    data[child.tag] = (child.text or "").strip()
        except ET.ParseError:
            pass
    return data


def load_definjected(subdir: str) -> dict[str, str]:
    data: dict[str, str] = {}
    folder = KO_DEFINJECTED / subdir
    if not folder.exists():
        return data
    for xml_path in sorted(folder.glob("*.xml")):
        try:
            tree = ET.parse(xml_path)
            for child in tree.getroot():
                if not child.tag:
                    continue
                if len(child) > 0:
                    for li in child:
                        text = (li.text or "").strip()
                        if "->" in text:
                            k, v = text.split("->", 1)
                            data[f"{child.tag}.{k.strip()}"] = v.strip()
                else:
                    data[child.tag] = (child.text or "").strip()
        except ET.ParseError:
            pass
    return data


def extract_rule(elem: ET.Element | None, rule_key: str) -> str:
    if elem is None:
        return ""
    rules = elem.find("rulesStrings")
    if rules is None:
        return ""
    for li in rules.findall("li"):
        text = (li.text or "").strip()
        prefix = f"{rule_key}->"
        if text.startswith(prefix):
            return text[len(prefix):].strip()
    return ""


def parse_quest_scripts(ko_qs: dict[str, str]) -> dict[str, QuestScriptInfo]:
    scripts: dict[str, QuestScriptInfo] = {}
    for xml_path in sorted(DEFS_DIR.rglob("*.xml")):
        try:
            text = xml_path.read_text(encoding="utf-8")
        except OSError:
            continue
        if "<QuestScriptDef" not in text:
            continue
        try:
            root = ET.fromstring(text)
        except ET.ParseError:
            continue
        for node in root.findall("QuestScriptDef"):
            def_name = (node.findtext("defName") or "").strip()
            if not def_name:
                continue
            qs = QuestScriptInfo(
                def_name=def_name,
                parent_name=node.attrib.get("ParentName", ""),
                en_name=extract_rule(node.find("questNameRules"), "questName"),
                en_desc=extract_rule(node.find("questDescriptionRules"), "questDescription"),
                ko_name=ko_qs.get(f"{def_name}.questNameRules.rulesStrings.questName", ""),
                ko_desc=ko_qs.get(f"{def_name}.questDescriptionRules.rulesStrings.questDescription", ""),
                source_file=str(xml_path.relative_to(ROOT)).replace("\\", "/"),
            )
            root_node = node.find("root")
            if root_node is not None:
                qs.en_objective = (root_node.findtext("objective") or "").strip()
                qs.ko_objective = ko_qs.get(f"{def_name}.root.objective", "")
                qs.en_usage = (root_node.findtext("usage") or "").strip()
                qs.ko_usage = ko_qs.get(f"{def_name}.root.usage", "")
                if root_node.findtext("rewardSilver"):
                    try:
                        qs.reward_silver = int(root_node.findtext("rewardSilver") or "0")
                    except ValueError:
                        pass
                if root_node.findtext("rewardTrust"):
                    qs.reward_trust = (root_node.findtext("rewardTrust") or "").strip()
                ri = root_node.find("rewardItems")
                if ri is not None:
                    for item in ri:
                        try:
                            qs.reward_items.append((item.tag, int((item.text or "0").strip())))
                        except ValueError:
                            pass
                for tag in ("requiredColonists", "durationDays", "hasRaid", "raidWaves", "raidPoints", "value", "bonus", "count", "amount"):
                    val = root_node.findtext(tag)
                    if val is not None:
                        qs.meta[tag] = val.strip()
            scripts[def_name] = qs

    # Inherit names for ParentName quests (e.g. *_Veterans)
    for qs in scripts.values():
        if qs.parent_name and qs.parent_name in scripts:
            parent = scripts[qs.parent_name]
            if not qs.en_name:
                qs.en_name = parent.en_name
            if not qs.ko_name:
                qs.ko_name = parent.ko_name
    return scripts


def parse_step_elem(li: ET.Element, ko_ql: dict[str, str], prefix: str) -> StepInfo:
    return StepInfo(
        id=(li.findtext("id") or "").strip(),
        en_label=(li.findtext("label") or "").strip(),
        ko_label=ko_ql.get(f"{prefix}.label", ""),
        en_desc=(li.findtext("description") or "").strip(),
        ko_desc=ko_ql.get(f"{prefix}.description", ""),
        en_reward=(li.findtext("rewardSummary") or "").strip(),
        ko_reward=ko_ql.get(f"{prefix}.rewardSummary", ""),
        quest_script=(li.findtext("questScript") or "").strip(),
        required_companies=[(c.text or "").strip() for c in li.findall("requiredCompanies/li") if c.text],
        intro_label_en=(li.findtext("introLabel") or "").strip(),
        intro_label_ko=ko_ql.get(f"{prefix}.introLabel", ""),
        intro_text_en=(li.findtext("introText") or "").strip(),
        intro_text_ko=ko_ql.get(f"{prefix}.introText", ""),
    )


def parse_questlines(ko_ql: dict[str, str]) -> list[QuestlineInfo]:
    qls: list[QuestlineInfo] = []
    for xml_path in sorted((DEFS_DIR / "Questlines").glob("*.xml")):
        try:
            root = ET.parse(xml_path).getroot()
        except ET.ParseError:
            continue
        for node in root.findall("Helodrace.Questlines.QuestlineDef"):
            def_name = (node.findtext("defName") or "").strip()
            if not def_name:
                continue
            ql = QuestlineInfo(
                def_name=def_name,
                en_label=(node.findtext("label") or "").strip(),
                ko_label=ko_ql.get(f"{def_name}.label", ""),
                en_desc=(node.findtext("description") or "").strip(),
                ko_desc=ko_ql.get(f"{def_name}.description", ""),
                category=(node.findtext("category") or "General").strip(),
                bridge_id=(node.findtext("bridgeId") or "").strip(),
                needs_comm=(node.findtext("needsCommLink") or "").strip().lower() == "true",
                custom_condition=(node.findtext("customConditionClass") or "").strip(),
                graph_col=int(node.findtext("graphColumn") or "-1"),
                graph_row=int(node.findtext("graphRow") or "-1"),
                order=int(node.findtext("order") or "0"),
                prerequisites=[(p.text or "").strip() for p in node.findall("prerequisites/li") if p.text],
                required_companies=[(c.text or "").strip() for c in node.findall("requiredUnlockedCompanies/li") if c.text],
                final_reward_en=(node.findtext("finalRewardLabel") or "").strip(),
                final_reward_ko=ko_ql.get(f"{def_name}.finalRewardLabel", ""),
            )
            for req in node.findall("requiredCompletedSteps/li"):
                q = (req.findtext("questline") or "").strip()
                s = (req.findtext("step") or "").strip()
                if q and s:
                    ql.required_steps.append((q, s))
            for link in node.findall("stepLinks/li"):
                s = (link.findtext("step") or "").strip()
                q = (link.findtext("questline") or "").strip()
                ls = (link.findtext("linkedStep") or "").strip()
                if s and q and ls:
                    ql.step_links.append((s, q, ls))
            for idx, li in enumerate(node.findall("steps/li")):
                ql.steps.append(parse_step_elem(li, ko_ql, f"{def_name}.steps.{idx}"))
            for s_idx, sub_li in enumerate(node.findall("subLines/li")):
                sub_prefix = f"{def_name}.subLines.{s_idx}"
                sub = SubLineInfo(
                    id=(sub_li.findtext("id") or "").strip(),
                    en_label=(sub_li.findtext("label") or "").strip(),
                    ko_label=ko_ql.get(f"{sub_prefix}.label", ""),
                    en_short=(sub_li.findtext("shortLabel") or "").strip(),
                    ko_short=ko_ql.get(f"{sub_prefix}.shortLabel", ""),
                )
                for st_idx, st_li in enumerate(sub_li.findall("steps/li")):
                    sub.steps.append(parse_step_elem(st_li, ko_ql, f"{sub_prefix}.steps.{st_idx}"))
                ql.sub_lines.append(sub)
            qls.append(ql)

    qls.sort(key=lambda x: (x.graph_col, x.graph_row, x.order, x.def_name))
    return qls


def parse_frontier_steps(en_keyed: dict[str, str], ko_keyed: dict[str, str]) -> list[dict]:
    steps: list[dict] = []
    if not FP_CS.exists():
        return steps
    src = FP_CS.read_text(encoding="utf-8")
    pattern = re.compile(
        r'new FrontierProgramStep\(FrontierProgramStage\.(\w+),\s*FrontierProgramPhase\.\w+,\s*(null|"([^"]+)"),?'
        r'(?:\s*(null|"([^"]+)"),\s*(\d+))?(.*?)\)',
        re.S,
    )
    for m in pattern.finditer(src):
        stage = m.group(1)
        quest_def = m.group(3) or ""
        doc_def = m.group(5) or ""
        doc_count = int(m.group(6) or "0")
        rest = m.group(7) or ""
        unlocks = re.findall(r"TelegraphCompany\.(\w+)", rest)
        steps.append(
            {
                "stage": stage,
                "quest_def": quest_def,
                "doc_def": doc_def,
                "doc_count": doc_count,
                "unlocks": unlocks,
                "ko_label": ko_keyed.get(f"HD_Questline_FP_{stage}_Label", stage),
                "en_label": en_keyed.get(f"HD_Questline_FP_{stage}_Label", stage),
                "ko_desc": ko_keyed.get(f"HD_Questline_FP_{stage}_Desc", ""),
            }
        )
    return steps


def fmt_dialogue(text: str) -> str:
    if not text:
        return "*(없음)*"
    return text.replace("\\n", "\n").strip()


def md_quote(text: str) -> str:
    cleaned = fmt_dialogue(text)
    return "\n".join(f"> {line}" if line else ">" for line in cleaned.splitlines())


def generate_markdown() -> str:
    en_keyed = load_keyed(EN_KEYED)
    ko_keyed = load_keyed(KO_KEYED)
    ko_ql = load_definjected("Helodrace.Questlines.QuestlineDef")
    ko_qs = load_definjected("QuestScriptDef")

    scripts = parse_quest_scripts(ko_qs)
    questlines = parse_questlines(ko_ql)
    fp_steps = parse_frontier_steps(en_keyed, ko_keyed)
    ql_by_def = {q.def_name: q for q in questlines}

    # Tally research docs across all quests
    doc_totals: dict[str, int] = defaultdict(int)
    doc_sources: list[tuple[str, str, int]] = []
    for st in fp_steps:
        if st["doc_def"] and st["doc_count"] > 0:
            doc_totals[st["doc_def"]] += st["doc_count"]
            doc_sources.append((f"국외개척장려프로그램 / {st['ko_label']}", st["doc_def"], st["doc_count"]))
    for ql in questlines:
        all_steps = list(ql.steps) + [st for sl in ql.sub_lines for st in sl.steps]
        for st in all_steps:
            qs = scripts.get(st.quest_script)
            if not qs:
                continue
            for d_def, cnt in qs.reward_items:
                if d_def in DOC_LABELS:
                    doc_totals[d_def] += cnt
                    title = ql.ko_label or ql.en_label
                    st_name = qs.ko_name or st.ko_label or st.en_label
                    doc_sources.append((f"{title} / {st_name}", d_def, cnt))

    lines: list[str] = []
    lines.append("# 헤로드 퀘스트라인 전체 흐름 및 텍스트 정리")
    lines.append("")
    lines.append("> 이 문서는 `Tools/QuestlineExporter/export_questlines.py`가 실제 `Defs`, `Languages`, `FrontierSettlementProgram.cs`를 읽어 자동 생성한 문서입니다.")
    lines.append("> 퀘스트나 텍스트를 수정한 뒤 `python Tools/QuestlineExporter/export_questlines.py` (또는 `RunQuestlineExporter.bat`)를 실행하면 최신 상태로 갱신됩니다.")
    lines.append("")

    # 1. Mermaid Flowchart
    lines.append("## 1. 전체 퀘스트라인 배치 및 흐름도")
    lines.append("")
    lines.append("```mermaid")
    lines.append("flowchart LR")
    for ql in questlines:
        title = (ql.ko_label or ql.en_label).replace('"', "'")
        pos = f"열{ql.graph_col}·행{ql.graph_row}" if ql.graph_col >= 0 else "자동"
        lines.append(f'    {ql.def_name}["{title} ({pos})"]')
    for ql in questlines:
        for pre in ql.prerequisites:
            lines.append(f"    {pre} --> {ql.def_name}")
        for req_q, req_s in ql.required_steps:
            lines.append(f'    {req_q} -->|"완료: {req_s}"| {ql.def_name}')
        for step_id, target_q, target_s in ql.step_links:
            lines.append(f'    {ql.def_name} -.->|"{step_id} → {target_s}"| {target_q}')
    lines.append("```")
    lines.append("")

    # 2. Questline Summary Table
    lines.append("## 2. 퀘스트라인 목록 요약")
    lines.append("")
    lines.append("| 퀘스트라인 (KO / EN) | DefName | 배치 (열, 행) | 단계 수 | 해금 조건 | 최종 보상 |")
    lines.append("|---|---|---:|---:|---|---|")
    for ql in questlines:
        title = f"{ql.ko_label or ql.en_label} (`{ql.en_label}`)"
        pos = f"({ql.graph_col}, {ql.graph_row})"
        if ql.bridge_id == "__FRONTIER_PROGRAM__":
            step_cnt = str(len(fp_steps))
        elif ql.bridge_id == "__HIGH_CONTACT__":
            step_cnt = "3루트 분기"
        elif ql.sub_lines:
            total_sub = sum(len(sl.steps) for sl in ql.sub_lines)
            step_cnt = f"{len(ql.sub_lines)}라인 / {total_sub}단계"
        else:
            step_cnt = str(len(ql.steps))

        conds: list[str] = []
        if ql.needs_comm:
            conds.append("통신망 필요")
        for c in ql.required_companies:
            conds.append(f"회사 해금: {COMPANY_LABELS.get(c, c)}")
        for rq, rs in ql.required_steps:
            rq_name = ql_by_def[rq].ko_label if rq in ql_by_def else rq
            conds.append(f"선행 단계: {rq_name}({rs})")
        if ql.custom_condition:
            conds.append(ql.custom_condition.split(".")[-1])
        cond_str = ", ".join(conds) if conds else "-"
        final_r = ql.ko_label and (ql.final_reward_ko or ql.final_reward_en) or "-"
        lines.append(f"| {title} | `{ql.def_name}` | {pos} | {step_cnt} | {cond_str} | {final_r} |")
    lines.append("")

    # 3. Research Document Supply Summary
    lines.append("## 3. 퀘스트별 연구 문서 공급 집계")
    lines.append("")
    lines.append("| 연구 문서 | 지급 수량 | 총 연구량 (장당 350 기준) |")
    lines.append("|---|---:|---:|")
    grand_docs = 0
    for d_def, d_label in DOC_LABELS.items():
        cnt = doc_totals.get(d_def, 0)
        grand_docs += cnt
        lines.append(f"| {d_label} (`{d_def}`) | {cnt}장 | {cnt * 350:,} |")
    lines.append(f"| **합계** | **{grand_docs}장** | **{grand_docs * 350:,}** |")
    lines.append("")

    # 4. Detailed Questlines & Dialogues
    lines.append("## 4. 퀘스트라인별 상세 흐름 및 대사")
    lines.append("")
    used_scripts: set[str] = set()

    for ql in questlines:
        lines.append(f"### {ql.ko_label or ql.en_label} (`{ql.def_name}`)")
        lines.append("")
        if ql.ko_desc:
            lines.append(f"- **설명 (KO)**: {ql.ko_desc}")
        if ql.en_desc:
            lines.append(f"- **설명 (EN)**: {ql.en_desc}")
        lines.append("")

        # Frontier Program (C# bridged)
        if ql.bridge_id == "__FRONTIER_PROGRAM__":
            lines.append("| 순서 | 단계 | 퀘스트명 | 회사 해금 | 연구 문서 | 요약 |")
            lines.append("|---:|---|---|---|---|---|")
            for idx, st in enumerate(fp_steps, 1):
                unlocks_str = ", ".join(COMPANY_LABELS.get(u, u) for u in st["unlocks"]) or "-"
                doc_str = f"{DOC_LABELS.get(st['doc_def'], st['doc_def'])} x{st['doc_count']}" if st["doc_def"] else (
                    "*(시범 운용 Pt.1 연동)*" if st["stage"] == "WeaponTrial" else "-"
                )
                lines.append(f"| {idx} | `{st['stage']}` | {st['ko_label']} | {unlocks_str} | {doc_str} | {st['ko_desc']} |")
            lines.append("")

            for st in fp_steps:
                qdef = st["quest_def"]
                if not qdef or qdef not in scripts:
                    continue
                for variant_label, variant_def in [("기본(서부개척시대)", qdef), ("대전기 참전용사 분기", f"{qdef}_Veterans")]:
                    qs = scripts.get(variant_def)
                    if not qs:
                        continue
                    used_scripts.add(variant_def)
                    lines.append(f"#### {qs.ko_name or st['ko_label']} — {variant_label} (`{variant_def}`)")
                    lines.append("")
                    lines.append("**한국어 대사**")
                    lines.append(md_quote(qs.ko_desc))
                    lines.append("")
                    lines.append("**영어 원문**")
                    lines.append(md_quote(qs.en_desc))
                    lines.append("")
            continue

        # High Contact (C# bridged)
        if ql.bridge_id == "__HIGH_CONTACT__":
            hc_scripts = [qs for qs in scripts.values() if qs.def_name.startswith("HD_Quest_HighContact")]
            lines.append(f"프로비던스 주 접촉은 3개 루트(상업조합 / 외지인 연합 / 제국)로 분기되며, 총 {len(hc_scripts)}개 퀘스트 스크립트로 구성됩니다.")
            lines.append("")
            lines.append("| DefName | 한국어 제목 | 영어 제목 | 출처 |")
            lines.append("|---|---|---|---|")
            for qs in hc_scripts:
                used_scripts.add(qs.def_name)
                lines.append(f"| `{qs.def_name}` | {qs.ko_name or '-'} | {qs.en_name or '-'} | `{qs.source_file}` |")
            lines.append("")
            continue

        # Generic Sub-Lines (e.g. Contacts)
        if ql.sub_lines:
            for sl in ql.sub_lines:
                lines.append(f"#### 라인: {sl.ko_label or sl.en_label} (`{sl.id}`)")
                lines.append("")
                for st in sl.steps:
                    qs = scripts.get(st.quest_script)
                    if st.quest_script:
                        used_scripts.add(st.quest_script)
                    req_co = ", ".join(COMPANY_LABELS.get(c, c) for c in st.required_companies) or "-"
                    lines.append(f"- **단계**: {st.ko_label or st.en_label} (`{st.id}` → `{st.quest_script}`) / 해금 조건 회사: {req_co}")
                    lines.append(f"- **보상 요약**: {st.ko_reward or st.en_reward or '-'}")
                    if st.intro_text_ko:
                        lines.append(f"- **십장 소개 편지 ({st.intro_label_ko})**:")
                        lines.append(md_quote(st.intro_text_ko))
                    if qs:
                        lines.append("- **의뢰 대사 (KO)**:")
                        lines.append(md_quote(qs.ko_desc))
                        lines.append("- **의뢰 대사 (EN)**:")
                        lines.append(md_quote(qs.en_desc))
                    lines.append("")
            continue

        # Generic Linear Steps (WeaponTrials, NightShift, etc.)
        lines.append("| 단계 | 퀘스트명 (KO / EN) | DefName | 보상 요약 |")
        lines.append("|---|---|---|---|")
        for st in ql.steps:
            qs = scripts.get(st.quest_script)
            ko_t = (qs.ko_name if qs else "") or st.ko_label
            en_t = (qs.en_name if qs else "") or st.en_label
            lines.append(f"| `{st.id}` | {ko_t} (`{en_t}`) | `{st.quest_script}` | {st.ko_reward or st.en_reward or '-'} |")
        lines.append("")

        for st in ql.steps:
            qs = scripts.get(st.quest_script)
            if not qs:
                continue
            used_scripts.add(st.quest_script)
            lines.append(f"#### {qs.ko_name or st.ko_label} (`{qs.def_name}`)")
            lines.append("")
            if qs.ko_objective:
                lines.append(f"- **목표**: {qs.ko_objective}")
            if qs.reward_items:
                items_str = ", ".join(f"{DOC_LABELS.get(k, k)} x{v}" for k, v in qs.reward_items)
                lines.append(f"- **지급 아이템 보상**: {items_str}")
            if qs.meta:
                meta_str = ", ".join(f"{k}={v}" for k, v in qs.meta.items())
                lines.append(f"- **설정 파라미터**: `{meta_str}`")
            lines.append("")
            lines.append("**한국어 대사**")
            lines.append(md_quote(qs.ko_desc))
            lines.append("")
            lines.append("**영어 원문**")
            lines.append(md_quote(qs.en_desc))
            lines.append("")

    # 5. Automated Integrity Checks
    lines.append("## 5. 자동 무결성 점검")
    lines.append("")
    issues: list[str] = []
    for def_name in sorted(used_scripts):
        qs = scripts.get(def_name)
        if not qs:
            issues.append(f"- **누락된 QuestScriptDef**: `{def_name}`")
            continue
        if qs.en_desc and not qs.ko_desc:
            issues.append(f"- **한국어 대사 누락**: `{def_name}`")
        if qs.en_name and not qs.ko_name:
            issues.append(f"- **한국어 제목 누락**: `{def_name}`")
    for ql in questlines:
        for s, tq, ts in ql.step_links:
            if tq not in ql_by_def:
                issues.append(f"- **깨진 stepLink 대상 퀘스트라인**: `{ql.def_name}.{s}` → `{tq}`")
        for rq, rs in ql.required_steps:
            if rq not in ql_by_def:
                issues.append(f"- **깨진 requiredCompletedSteps 대상**: `{ql.def_name}` → `{rq}.{rs}`")

    if issues:
        lines.extend(issues)
    else:
        lines.append("- 검증된 모든 퀘스트라인 링크와 영·한 대사/제목에서 누락이나 오류가 발견되지 않았습니다.")
    lines.append("")

    return "\n".join(lines)


def main() -> int:
    content = generate_markdown()
    OUTPUT_MD.write_text(content, encoding="utf-8")
    print(f"Generated: {OUTPUT_MD} ({len(content):,} chars)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
