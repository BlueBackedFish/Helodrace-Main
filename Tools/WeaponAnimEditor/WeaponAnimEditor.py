#!/usr/bin/env python3
"""Helodrace weapon animation editor: keyframe reload / jam-clearing / idle clips with live preview.

Run with RunWeaponAnimEditor.bat (or: python WeaponAnimEditor.py [file.hdanim.json]).
Only needs Python + tkinter. Pillow, if installed, renders part textures; otherwise parts are
drawn as coloured rectangles.
"""
import math
import os
import sys
import time
import tkinter as tk
from tkinter import filedialog, messagebox, simpledialog, ttk

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.dirname(os.path.dirname(HERE)))  # Helodrace-Main root (ToolUi.py)

import weapon_anim_core as core  # noqa: E402

try:
    from ToolUi import PALETTE, setup_theme  # noqa: E402
except Exception:  # pragma: no cover - standalone fallback
    PALETTE = {"bg": "#f4f6f8", "panel": "#ffffff", "panel_alt": "#eef2f6", "text": "#17202a",
               "muted": "#5e6b78", "border": "#c9d3df", "accent": "#2f6fed", "editor_bg": "#fbfcfe"}

    def setup_theme(root, title=None, geometry=None):
        if title:
            root.title(title)
        if geometry:
            root.geometry(geometry)

try:
    from PIL import Image, ImageDraw, ImageTk
    HAVE_PIL = True
except Exception:
    HAVE_PIL = False

CH_COLORS = {"x": "#d9534f", "y": "#3a9d5d", "rot": "#2f6fed", "alpha": "#8e6bbf"}
SNAP = 0.01


class App:
    def __init__(self, root, path=None):
        self.root = root
        setup_theme(root, "Helodrace Weapon Animation Editor", "1500x900")
        self.doc = core.new_document()
        self.path = None
        self.dirty = False
        self.clip_id = self.doc["clips"][0]["id"]
        self.t = 0.0
        self.playing = False
        self.play_started = 0.0
        self.play_base = 0.0
        self.last_t = 0.0
        self.undo, self.redo = [], []
        self.sel_part = "body"
        self.sel_key = None      # (part, channel, index)
        self.sel_event = None    # index
        self.view = [60.0, 160.0, 2.0]  # x, y, scale
        self.tex_cache = {}
        self.photo = None
        self.drag = None
        self.flash_text = ("", 0.0)
        self.vars = {}
        self.build_ui()
        if path:
            self.open_file(path)
        self.refresh_all()
        self.tick()

    # ------------------------------------------------------------ helpers
    @property
    def clip(self):
        return core.get_clip(self.doc, self.clip_id)

    def push_undo(self):
        self.undo.append(core.clone(self.doc))
        if len(self.undo) > 200:
            self.undo.pop(0)
        self.redo.clear()
        self.dirty = True

    def do_undo(self, _e=None):
        if self.undo:
            self.redo.append(core.clone(self.doc))
            self.doc = self.undo.pop()
            self.fix_selection()
            self.refresh_all()

    def do_redo(self, _e=None):
        if self.redo:
            self.undo.append(core.clone(self.doc))
            self.doc = self.redo.pop()
            self.fix_selection()
            self.refresh_all()

    def fix_selection(self):
        if not core.get_clip(self.doc, self.clip_id):
            self.clip_id = self.doc["clips"][0]["id"] if self.doc["clips"] else None
        if not core.get_part(self.doc, self.sel_part):
            self.sel_part = self.doc["parts"][0]["id"] if self.doc["parts"] else None
        self.sel_key = None
        self.sel_event = None

    # ----------------------------------------------------------------- UI
    def build_ui(self):
        r = self.root
        bar = ttk.Frame(r, style="Toolbar.TFrame")
        bar.pack(fill=tk.X)
        for text, cmd in (("New", self.cmd_new), ("Open", self.cmd_open), ("Save", self.cmd_save),
                          ("Save As", self.cmd_save_as), ("Export XML", self.cmd_export),
                          ("Validate", self.cmd_validate), ("Undo", self.do_undo), ("Redo", self.do_redo)):
            ttk.Button(bar, text=text, command=cmd).pack(side=tk.LEFT, padx=2, pady=4)
        ttk.Label(bar, text="  Clip:").pack(side=tk.LEFT)
        self.clip_combo = ttk.Combobox(bar, state="readonly", width=24)
        self.clip_combo.pack(side=tk.LEFT, padx=4)
        self.clip_combo.bind("<<ComboboxSelected>>", self.on_clip_pick)
        ttk.Button(bar, text="+ Clip", command=self.cmd_add_clip).pack(side=tk.LEFT, padx=2)
        ttk.Button(bar, text="Dup", command=self.cmd_dup_clip).pack(side=tk.LEFT, padx=2)
        ttk.Button(bar, text="Del", command=self.cmd_del_clip).pack(side=tk.LEFT, padx=2)
        ttk.Label(bar, text="   ").pack(side=tk.LEFT)
        self.play_btn = ttk.Button(bar, text="Play (Space)", style="Accent.TButton", command=self.toggle_play)
        self.play_btn.pack(side=tk.LEFT, padx=2)
        ttk.Label(bar, text=" Speed:").pack(side=tk.LEFT)
        self.speed = ttk.Combobox(bar, state="readonly", width=5, values=["0.1", "0.25", "0.5", "1", "2"])
        self.speed.set("1")
        self.speed.pack(side=tk.LEFT)
        self.autokey = tk.BooleanVar(value=True)
        ttk.Checkbutton(bar, text="Auto-key", variable=self.autokey).pack(side=tk.LEFT, padx=8)
        self.loop_prev = tk.BooleanVar(value=True)
        ttk.Checkbutton(bar, text="Loop preview", variable=self.loop_prev).pack(side=tk.LEFT)
        self.status = ttk.Label(bar, text="", style="Status.TLabel")
        self.status.pack(side=tk.RIGHT, padx=8)

        main = ttk.PanedWindow(r, orient=tk.HORIZONTAL)
        main.pack(fill=tk.BOTH, expand=True)
        left = ttk.Frame(main, width=260)
        center = ttk.Frame(main)
        right = ttk.Frame(main, width=330)
        main.add(left, weight=0)
        main.add(center, weight=1)
        main.add(right, weight=0)

        # left: part tree
        ttk.Label(left, text="Parts (hierarchy)", style="Title.TLabel").pack(anchor=tk.W, padx=6, pady=(6, 2))
        self.tree = ttk.Treeview(left, show="tree", selectmode="browse")
        self.tree.pack(fill=tk.BOTH, expand=True, padx=6)
        self.tree.bind("<<TreeviewSelect>>", self.on_tree_select)
        pb = ttk.Frame(left)
        pb.pack(fill=tk.X, padx=6, pady=4)
        ttk.Button(pb, text="+ Part", command=self.cmd_add_part).pack(side=tk.LEFT, padx=2)
        ttk.Button(pb, text="+ Child", command=lambda: self.cmd_add_part(child=True)).pack(side=tk.LEFT, padx=2)
        ttk.Button(pb, text="Delete", command=self.cmd_del_part).pack(side=tk.LEFT, padx=2)
        ttk.Label(left, text="Weapon", style="Title.TLabel").pack(anchor=tk.W, padx=6, pady=(8, 2))
        wf = ttk.Frame(left)
        wf.pack(fill=tk.X, padx=6, pady=(0, 6))
        for i, (key, label) in enumerate((("name", "Name"), ("frameDef", "Frame Def"), ("pixelsPerCell", "Px / cell"))):
            ttk.Label(wf, text=label).grid(row=i, column=0, sticky=tk.W)
            v = tk.StringVar()
            self.vars["w_" + key] = v
            e = ttk.Entry(wf, textvariable=v, width=20)
            e.grid(row=i, column=1, sticky=tk.EW, pady=1)
            e.bind("<Return>", self.apply_weapon)
            e.bind("<FocusOut>", self.apply_weapon)
        wf.columnconfigure(1, weight=1)

        # center: preview + timeline
        vsplit = ttk.PanedWindow(center, orient=tk.VERTICAL)
        vsplit.pack(fill=tk.BOTH, expand=True)
        self.canvas = tk.Canvas(vsplit, bg=PALETTE["editor_bg"], highlightthickness=0, height=470)
        vsplit.add(self.canvas, weight=3)
        self.tl = tk.Canvas(vsplit, bg="#ffffff", highlightthickness=0, height=300)
        vsplit.add(self.tl, weight=2)
        self.canvas.bind("<ButtonPress-1>", self.pv_down)
        self.canvas.bind("<B1-Motion>", self.pv_move)
        self.canvas.bind("<ButtonRelease-1>", self.pv_up)
        self.canvas.bind("<ButtonPress-2>", self.pan_down)
        self.canvas.bind("<B2-Motion>", self.pan_move)
        self.canvas.bind("<ButtonPress-3>", self.pan_down)
        self.canvas.bind("<B3-Motion>", self.pan_move)
        self.canvas.bind("<MouseWheel>", self.pv_wheel)
        self.canvas.bind("<Configure>", lambda e: self.draw_preview())
        self.tl.bind("<ButtonPress-1>", self.tl_down)
        self.tl.bind("<B1-Motion>", self.tl_move)
        self.tl.bind("<ButtonRelease-1>", self.tl_up)
        self.tl.bind("<Configure>", lambda e: self.draw_timeline())
        r.bind("<space>", self.on_space)
        r.bind("<Delete>", self.on_delete)
        r.bind("<Control-z>", self.do_undo)
        r.bind("<Control-y>", self.do_redo)
        r.bind("<Control-s>", lambda e: self.cmd_save())
        r.bind("<Left>", lambda e: self.step(-1))
        r.bind("<Right>", lambda e: self.step(1))
        r.bind("k", lambda e: self.key_selected_part())

        # right: properties
        nb = ttk.Notebook(right)
        nb.pack(fill=tk.BOTH, expand=True, padx=4, pady=4)
        tp = ttk.Frame(nb)
        tc = ttk.Frame(nb)
        te = ttk.Frame(nb)
        nb.add(tp, text="Part")
        nb.add(tc, text="Clip")
        nb.add(te, text="Events")
        self.build_part_tab(tp)
        self.build_clip_tab(tc)
        self.build_event_tab(te)

    def field(self, parent, row, key, label, width=14, values=None, cmd=None):
        ttk.Label(parent, text=label).grid(row=row, column=0, sticky=tk.W, padx=4, pady=1)
        v = tk.StringVar()
        self.vars[key] = v
        if values:
            w = ttk.Combobox(parent, textvariable=v, values=values, width=width)
            w.bind("<<ComboboxSelected>>", cmd)
        else:
            w = ttk.Entry(parent, textvariable=v, width=width)
        w.bind("<Return>", cmd)
        w.bind("<FocusOut>", cmd)
        w.grid(row=row, column=1, sticky=tk.EW, padx=4, pady=1)
        return w

    def build_part_tab(self, f):
        f.columnconfigure(1, weight=1)
        ttk.Label(f, text="Rest pose (applies to every clip)", style="Title.TLabel").grid(row=0, column=0, columnspan=2, sticky=tk.W, padx=4, pady=4)
        rows = (("p_id", "Id"), ("p_label", "Label"), ("p_parent", "Parent"), ("p_texture", "Texture"),
                ("p_offset", "Offset x,y"), ("p_size", "Size w,h"), ("p_pivot", "Pivot x,y"),
                ("p_layer", "Layer"), ("p_color", "Color"))
        for i, (k, lab) in enumerate(rows, 1):
            self.field(f, i, k, lab, cmd=self.apply_part)
        n = len(rows) + 1
        ttk.Separator(f).grid(row=n, column=0, columnspan=2, sticky=tk.EW, pady=6)
        ttk.Label(f, text="Pose at playhead (delta from rest)", style="Title.TLabel").grid(row=n + 1, column=0, columnspan=2, sticky=tk.W, padx=4)
        for i, ch in enumerate(core.CHANNELS):
            self.field(f, n + 2 + i, "d_" + ch, ch, cmd=self.apply_pose_field)
        bf = ttk.Frame(f)
        bf.grid(row=n + 7, column=0, columnspan=2, sticky=tk.W, padx=4, pady=6)
        ttk.Button(bf, text="Key all channels (K)", command=self.key_selected_part).pack(side=tk.LEFT, padx=2)
        ttk.Button(bf, text="Clear part tracks", command=self.clear_part_tracks).pack(side=tk.LEFT, padx=2)
        ttk.Separator(f).grid(row=n + 8, column=0, columnspan=2, sticky=tk.EW, pady=6)
        ttk.Label(f, text="Selected key", style="Title.TLabel").grid(row=n + 9, column=0, columnspan=2, sticky=tk.W, padx=4)
        self.field(f, n + 10, "k_t", "Time (s)", cmd=self.apply_key)
        self.field(f, n + 11, "k_v", "Value", cmd=self.apply_key)
        self.field(f, n + 12, "k_ease", "Ease", values=list(core.EASES), cmd=self.apply_key)
        ttk.Label(f, text="Preview: drag = move part, Shift+drag = rotate,\nwheel = zoom, right/middle drag = pan.\nTimeline: click = scrub, drag key = retime,\nDel = delete key.", style="Status.TLabel", justify=tk.LEFT).grid(row=n + 13, column=0, columnspan=2, sticky=tk.W, padx=4, pady=8)

    def build_clip_tab(self, f):
        f.columnconfigure(1, weight=1)
        self.field(f, 0, "c_id", "Id", cmd=self.apply_clip)
        self.field(f, 1, "c_kind", "Kind", values=list(core.CLIP_KINDS), cmd=self.apply_clip)
        self.field(f, 2, "c_length", "Length (s)", cmd=self.apply_clip)
        self.field(f, 3, "c_variant", "Reload variant", values=list(core.RELOAD_VARIANTS), cmd=self.apply_clip)
        self.field(f, 4, "c_stoppage", "Stoppage", values=list(core.STOPPAGES), cmd=self.apply_clip)
        self.field(f, 5, "c_weight", "Idle weight", cmd=self.apply_clip)
        self.loop_var = tk.BooleanVar()
        ttk.Checkbutton(f, text="Loop (seamless)", variable=self.loop_var, command=self.apply_clip).grid(row=6, column=0, columnspan=2, sticky=tk.W, padx=4, pady=4)
        ttk.Label(f, text="reload: variant tells the runtime when to use it\n(tactical = mag not empty, empty = bolt locked back).\nclear_jam: stoppage = which malfunction it clears.\nidle: random/weighted pick while the weapon is held;\nloop clips must end where they begin.", style="Status.TLabel", justify=tk.LEFT).grid(row=7, column=0, columnspan=2, sticky=tk.W, padx=4, pady=8)

    def build_event_tab(self, f):
        f.columnconfigure(0, weight=1)
        self.ev_list = tk.Listbox(f, height=14, exportselection=False)
        self.ev_list.grid(row=0, column=0, columnspan=2, sticky=tk.NSEW, padx=4, pady=4)
        self.ev_list.bind("<<ListboxSelect>>", self.on_event_pick)
        ff = ttk.Frame(f)
        ff.grid(row=1, column=0, columnspan=2, sticky=tk.EW)
        ff.columnconfigure(1, weight=1)
        self.field(ff, 0, "e_name", "Event", values=list(core.EVENT_NAMES), cmd=self.apply_event)
        self.field(ff, 1, "e_value", "Value", cmd=self.apply_event)
        self.field(ff, 2, "e_t", "Time (s)", cmd=self.apply_event)
        bf = ttk.Frame(f)
        bf.grid(row=2, column=0, columnspan=2, sticky=tk.W, padx=4, pady=6)
        ttk.Button(bf, text="Add at playhead", command=self.add_event).pack(side=tk.LEFT, padx=2)
        ttk.Button(bf, text="Delete", command=self.del_event).pack(side=tk.LEFT, padx=2)
        ttk.Label(f, text="Events are triggers for the runtime (sound, ejection,\nmag swap, ammo refill, jam cleared). The preview shows\nthe name when the playhead passes one.", style="Status.TLabel", justify=tk.LEFT).grid(row=3, column=0, columnspan=2, sticky=tk.W, padx=4, pady=8)

    # --------------------------------------------------------- refreshing
    def refresh_all(self):
        self.vars["w_name"].set(self.doc["weapon"]["name"])
        self.vars["w_frameDef"].set(self.doc["weapon"].get("frameDef", ""))
        self.vars["w_pixelsPerCell"].set(str(self.doc["weapon"].get("pixelsPerCell", 128)))
        self.refresh_tree()
        self.refresh_clip_combo()
        self.refresh_part_fields()
        self.refresh_clip_fields()
        self.refresh_events()
        self.refresh_pose_fields()
        self.refresh_key_fields()
        self.draw_preview()
        self.draw_timeline()
        self.update_title()

    def update_title(self):
        name = os.path.basename(self.path) if self.path else "untitled"
        self.root.title("Helodrace Weapon Animation Editor - %s%s" % (name, " *" if self.dirty else ""))

    def refresh_tree(self):
        self.tree.delete(*self.tree.get_children())
        parts = {p["id"]: p for p in self.doc["parts"]}

        def add(pid, parent):
            self.tree.insert(parent, tk.END, iid=pid, text="%s  (%s)" % (parts[pid]["label"], pid), open=True)
            for q in self.doc["parts"]:
                if q.get("parent") == pid:
                    add(q["id"], pid)
        for p in self.doc["parts"]:
            if not p.get("parent") or p["parent"] not in parts:
                add(p["id"], "")
        if self.sel_part and self.tree.exists(self.sel_part):
            self.tree.selection_set(self.sel_part)

    def refresh_clip_combo(self):
        ids = [c["id"] for c in self.doc["clips"]]
        self.clip_combo["values"] = ["%s [%s]" % (c["id"], c["kind"]) for c in self.doc["clips"]]
        if self.clip_id in ids:
            self.clip_combo.current(ids.index(self.clip_id))

    def refresh_part_fields(self):
        p = core.get_part(self.doc, self.sel_part)
        v = self.vars
        if not p:
            return
        v["p_id"].set(p["id"])
        v["p_label"].set(p.get("label", ""))
        v["p_parent"].set(p.get("parent", ""))
        v["p_texture"].set(p.get("texture", ""))
        v["p_offset"].set("%g, %g" % tuple(p["offset"]))
        v["p_size"].set("%g, %g" % tuple(p["size"]))
        v["p_pivot"].set("%g, %g" % tuple(p["pivot"]))
        v["p_layer"].set("%g" % p["layer"])
        v["p_color"].set(p.get("color", "#888888"))

    def refresh_clip_fields(self):
        c = self.clip
        if not c:
            return
        v = self.vars
        v["c_id"].set(c["id"])
        v["c_kind"].set(c["kind"])
        v["c_length"].set("%g" % c["length"])
        v["c_variant"].set(c.get("variant", ""))
        v["c_stoppage"].set(c.get("stoppage", ""))
        v["c_weight"].set("%g" % c.get("weight", 1.0))
        self.loop_var.set(bool(c.get("loop")))

    def refresh_events(self):
        self.ev_list.delete(0, tk.END)
        c = self.clip
        if not c:
            return
        for e in c["events"]:
            self.ev_list.insert(tk.END, "%.2fs  %s %s" % (e["t"], e["name"], e.get("value", "")))
        if self.sel_event is not None and self.sel_event < len(c["events"]):
            self.ev_list.selection_set(self.sel_event)
            e = c["events"][self.sel_event]
            self.vars["e_name"].set(e["name"])
            self.vars["e_value"].set(e.get("value", ""))
            self.vars["e_t"].set("%g" % e["t"])

    def refresh_pose_fields(self):
        pose = core.pose_at(self.doc, self.clip, self.t).get(self.sel_part)
        if pose:
            for ch in core.CHANNELS:
                self.vars["d_" + ch].set("%.2f" % pose[ch])

    def refresh_key_fields(self):
        k = self.current_key()
        for n in ("k_t", "k_v", "k_ease"):
            self.vars[n].set("")
        if k:
            self.vars["k_t"].set("%g" % k["t"])
            self.vars["k_v"].set("%g" % k["v"])
            self.vars["k_ease"].set(k.get("ease", "linear"))

    def current_key(self):
        if not self.sel_key or not self.clip:
            return None
        tr = core.get_track(self.clip, self.sel_key[0], self.sel_key[1])
        if tr and self.sel_key[2] < len(tr["keys"]):
            return tr["keys"][self.sel_key[2]]
        return None

    # ------------------------------------------------------------- inputs
    def parse2(self, s, fallback):
        try:
            a, b = [float(x) for x in s.replace(";", ",").split(",")]
            return [a, b]
        except Exception:
            return fallback

    def parsef(self, s, fallback):
        try:
            return float(s)
        except Exception:
            return fallback

    def apply_weapon(self, _e=None):
        w = self.doc["weapon"]
        new = (self.vars["w_name"].get().strip() or w["name"], self.vars["w_frameDef"].get().strip(),
               self.parsef(self.vars["w_pixelsPerCell"].get(), w["pixelsPerCell"]))
        if new != (w["name"], w.get("frameDef", ""), w["pixelsPerCell"]):
            self.push_undo()
            w["name"], w["frameDef"], w["pixelsPerCell"] = new
            self.update_title()

    def apply_part(self, _e=None):
        p = core.get_part(self.doc, self.sel_part)
        if not p:
            return
        v = self.vars
        new = {"label": v["p_label"].get(), "parent": v["p_parent"].get().strip(),
               "texture": v["p_texture"].get().strip(), "offset": self.parse2(v["p_offset"].get(), p["offset"]),
               "size": self.parse2(v["p_size"].get(), p["size"]), "pivot": self.parse2(v["p_pivot"].get(), p["pivot"]),
               "layer": self.parsef(v["p_layer"].get(), p["layer"]), "color": v["p_color"].get().strip() or "#888888"}
        newid = v["p_id"].get().strip()
        if new["parent"] == p["id"] or (new["parent"] and not core.get_part(self.doc, new["parent"])) \
                or new["parent"] in core.descendants(self.doc, p["id"]):
            new["parent"] = p.get("parent", "")
        changed = any(p.get(k) != val for k, val in new.items())
        rename = newid and newid != p["id"] and not core.get_part(self.doc, newid) and newid.replace("_", "").isalnum()
        if changed or rename:
            self.push_undo()
            p.update(new)
            if rename:
                old = p["id"]
                p["id"] = newid
                for q in self.doc["parts"]:
                    if q.get("parent") == old:
                        q["parent"] = newid
                for c in self.doc["clips"]:
                    for tr in c["tracks"]:
                        if tr["part"] == old:
                            tr["part"] = newid
                self.sel_part = newid
            self.tex_cache.clear()
            self.refresh_all()

    def apply_clip(self, _e=None):
        c = self.clip
        if not c:
            return
        v = self.vars
        self.push_undo()
        newid = v["c_id"].get().strip()
        if newid and newid != c["id"] and not core.get_clip(self.doc, newid):
            c["id"] = newid
            self.clip_id = newid
        c["kind"] = v["c_kind"].get() or c["kind"]
        c["length"] = max(0.05, self.parsef(v["c_length"].get(), c["length"]))
        c["loop"] = bool(self.loop_var.get())
        for key, name in (("variant", "c_variant"), ("stoppage", "c_stoppage")):
            val = v[name].get().strip()
            if val and ((key == "variant" and c["kind"] == "reload") or (key == "stoppage" and c["kind"] == "clear_jam")):
                c[key] = val
            else:
                c.pop(key, None)
        if c["kind"] == "idle":
            c["weight"] = self.parsef(v["c_weight"].get(), 1.0)
        else:
            c.pop("weight", None)
        self.t = min(self.t, c["length"])
        self.refresh_all()

    def apply_pose_field(self, _e=None):
        c = self.clip
        if not c or not self.sel_part:
            return
        cur = core.pose_at(self.doc, c, self.t)[self.sel_part]
        for ch in core.CHANNELS:
            val = self.parsef(self.vars["d_" + ch].get(), cur[ch])
            if abs(val - cur[ch]) > 1e-6:
                self.set_key(self.sel_part, ch, val, push=True)
        self.refresh_all()

    def apply_key(self, _e=None):
        k = self.current_key()
        if not k:
            return
        self.push_undo()
        k["v"] = self.parsef(self.vars["k_v"].get(), k["v"])
        k["ease"] = self.vars["k_ease"].get() or "linear"
        newt = self.parsef(self.vars["k_t"].get(), k["t"])
        self.retime_key(newt)
        self.refresh_all()

    def retime_key(self, newt):
        tr = core.get_track(self.clip, self.sel_key[0], self.sel_key[1])
        k = tr["keys"][self.sel_key[2]]
        newt = round(max(0.0, min(self.clip["length"], newt)), 4)
        if any(o is not k and abs(o["t"] - newt) < 1e-6 for o in tr["keys"]):
            return
        k["t"] = newt
        tr["keys"].sort(key=lambda q: q["t"])
        self.sel_key = (self.sel_key[0], self.sel_key[1], tr["keys"].index(k))

    # ----------------------------------------------------- key operations
    def set_key(self, part, channel, value, push=True, t=None):
        c = self.clip
        t = round(self.t if t is None else t, 4)
        if push:
            self.push_undo()
        tr = core.get_track(c, part, channel, create=True)
        if not tr["keys"] and t > 1e-6:
            tr["keys"].append({"t": 0.0, "v": core.CHANNELS[channel], "ease": "ease_in_out"})
        for k in tr["keys"]:
            if abs(k["t"] - t) < 1e-6:
                k["v"] = value
                return
        tr["keys"].append({"t": t, "v": value, "ease": "ease_in_out"})
        tr["keys"].sort(key=lambda q: q["t"])

    def key_selected_part(self):
        if not self.clip or not self.sel_part:
            return
        pose = core.pose_at(self.doc, self.clip, self.t)[self.sel_part]
        self.push_undo()
        for ch in core.CHANNELS:
            if ch == "alpha" and core.get_track(self.clip, self.sel_part, ch) is None and abs(pose[ch] - 1) < 1e-9:
                continue
            self.set_key(self.sel_part, ch, pose[ch], push=False)
        self.refresh_all()

    def clear_part_tracks(self):
        if self.clip and self.sel_part:
            self.push_undo()
            self.clip["tracks"] = [t for t in self.clip["tracks"] if t["part"] != self.sel_part]
            self.sel_key = None
            self.refresh_all()

    def on_delete(self, e):
        if isinstance(self.root.focus_get(), (ttk.Entry, tk.Entry, ttk.Combobox)):
            return
        if self.sel_key and self.current_key():
            self.push_undo()
            tr = core.get_track(self.clip, self.sel_key[0], self.sel_key[1])
            del tr["keys"][self.sel_key[2]]
            if not tr["keys"]:
                self.clip["tracks"].remove(tr)
            self.sel_key = None
            self.refresh_all()
        elif self.sel_event is not None and self.clip and self.sel_event < len(self.clip["events"]):
            self.del_event()

    # ------------------------------------------------------------- events
    def add_event(self):
        if not self.clip:
            return
        self.push_undo()
        self.clip["events"].append({"t": round(self.t, 4), "name": self.vars["e_name"].get() or "sound",
                                    "value": self.vars["e_value"].get()})
        self.clip["events"].sort(key=lambda e: e["t"])
        self.sel_event = [e["t"] for e in self.clip["events"]].index(round(self.t, 4))
        self.refresh_all()

    def del_event(self):
        if self.sel_event is not None and self.clip and self.sel_event < len(self.clip["events"]):
            self.push_undo()
            del self.clip["events"][self.sel_event]
            self.sel_event = None
            self.refresh_all()

    def on_event_pick(self, _e=None):
        sel = self.ev_list.curselection()
        if sel:
            self.sel_event = sel[0]
            self.sel_key = None
            self.refresh_events()
            self.draw_timeline()

    def apply_event(self, _e=None):
        c = self.clip
        if not c or self.sel_event is None or self.sel_event >= len(c["events"]):
            return
        e = c["events"][self.sel_event]
        self.push_undo()
        e["name"] = self.vars["e_name"].get() or e["name"]
        val = self.vars["e_value"].get()
        if val:
            e["value"] = val
        else:
            e.pop("value", None)
        e["t"] = round(max(0.0, min(c["length"], self.parsef(self.vars["e_t"].get(), e["t"]))), 4)
        ref = e
        c["events"].sort(key=lambda q: q["t"])
        self.sel_event = c["events"].index(ref)
        self.refresh_all()

    # ----------------------------------------------------- commands: parts/clips
    def on_tree_select(self, _e=None):
        sel = self.tree.selection()
        if sel and sel[0] != self.sel_part:
            self.sel_part = sel[0]
            self.refresh_part_fields()
            self.refresh_pose_fields()
            self.draw_preview()

    def unique_id(self, base, existing):
        i = 1
        while "%s_%d" % (base, i) in existing:
            i += 1
        return "%s_%d" % (base, i)

    def cmd_add_part(self, child=False):
        self.push_undo()
        pid = self.unique_id("part", [p["id"] for p in self.doc["parts"]])
        p = core.new_part(pid, self.sel_part if child else "")
        self.doc["parts"].append(p)
        self.sel_part = pid
        self.refresh_all()

    def cmd_del_part(self):
        if not self.sel_part or len(self.doc["parts"]) <= 1:
            return
        gone = {self.sel_part} | set(core.descendants(self.doc, self.sel_part))
        if not messagebox.askyesno("Delete part", "Delete %s (and %d child parts)?" % (self.sel_part, len(gone) - 1)):
            return
        self.push_undo()
        self.doc["parts"] = [p for p in self.doc["parts"] if p["id"] not in gone]
        for c in self.doc["clips"]:
            c["tracks"] = [t for t in c["tracks"] if t["part"] not in gone]
        self.sel_part = self.doc["parts"][0]["id"]
        self.sel_key = None
        self.refresh_all()

    def on_clip_pick(self, _e=None):
        i = self.clip_combo.current()
        if i >= 0:
            self.clip_id = self.doc["clips"][i]["id"]
            self.t = 0.0
            self.sel_key = None
            self.sel_event = None
            self.refresh_all()

    def cmd_add_clip(self):
        kind = simpledialog.askstring("New clip", "Kind: " + ", ".join(core.CLIP_KINDS), initialvalue="reload", parent=self.root)
        if kind not in core.CLIP_KINDS:
            return
        self.push_undo()
        cid = self.unique_id(kind, [c["id"] for c in self.doc["clips"]])
        self.doc["clips"].append(core.new_clip(cid, kind))
        self.clip_id = cid
        self.t = 0.0
        self.refresh_all()

    def cmd_dup_clip(self):
        if not self.clip:
            return
        self.push_undo()
        c = core.clone(self.clip)
        c["id"] = self.unique_id(c["id"], [x["id"] for x in self.doc["clips"]])
        self.doc["clips"].append(c)
        self.clip_id = c["id"]
        self.refresh_all()

    def cmd_del_clip(self):
        if len(self.doc["clips"]) <= 1 or not self.clip:
            return
        if not messagebox.askyesno("Delete clip", "Delete clip %s?" % self.clip_id):
            return
        self.push_undo()
        self.doc["clips"] = [c for c in self.doc["clips"] if c["id"] != self.clip_id]
        self.clip_id = self.doc["clips"][0]["id"]
        self.fix_selection()
        self.refresh_all()

    # ------------------------------------------------------- file commands
    def confirm_discard(self):
        return not self.dirty or messagebox.askyesno("Unsaved changes", "Discard unsaved changes?")

    def cmd_new(self):
        if self.confirm_discard():
            self.doc = core.new_document()
            self.path = None
            self.dirty = False
            self.undo.clear()
            self.redo.clear()
            self.clip_id = self.doc["clips"][0]["id"]
            self.sel_part = "body"
            self.t = 0.0
            self.refresh_all()

    def cmd_open(self):
        if not self.confirm_discard():
            return
        p = filedialog.askopenfilename(initialdir=os.path.join(HERE, "samples"),
                                       filetypes=[("Weapon animation", "*.hdanim.json *.json"), ("All", "*.*")])
        if p:
            self.open_file(p)

    def open_file(self, p):
        try:
            self.doc = core.load(p)
        except Exception as ex:
            messagebox.showerror("Open failed", str(ex))
            return
        self.path = p
        self.dirty = False
        self.undo.clear()
        self.redo.clear()
        self.tex_cache.clear()
        self.clip_id = self.doc["clips"][0]["id"] if self.doc["clips"] else None
        self.sel_part = self.doc["parts"][0]["id"]
        self.sel_key = None
        self.sel_event = None
        self.t = 0.0
        self.refresh_all()

    def cmd_save(self):
        if not self.path:
            return self.cmd_save_as()
        core.save(self.doc, self.path)
        self.dirty = False
        self.update_title()
        self.status.config(text="saved " + os.path.basename(self.path))

    def cmd_save_as(self):
        p = filedialog.asksaveasfilename(defaultextension=".hdanim.json", initialdir=os.path.join(HERE, "samples"),
                                         initialfile=self.doc["weapon"]["name"] + ".hdanim.json",
                                         filetypes=[("Weapon animation", "*.hdanim.json")])
        if p:
            self.path = p
            self.cmd_save()

    def cmd_export(self):
        issues = [m for lvl, m in core.validate(self.doc) if lvl == "error"]
        if issues:
            messagebox.showerror("Cannot export", "\n".join(issues))
            return
        p = filedialog.asksaveasfilename(defaultextension=".xml", initialfile="HDAnim_%s.xml" % self.doc["weapon"]["name"],
                                         filetypes=[("XML", "*.xml")])
        if p:
            with open(p, "w", encoding="utf-8", newline="\n") as f:
                f.write(core.export_xml(self.doc))
            self.status.config(text="exported " + os.path.basename(p))

    def cmd_validate(self):
        issues = core.validate(self.doc)
        if not issues:
            messagebox.showinfo("Validate", "No problems found.")
        else:
            messagebox.showwarning("Validate", "\n".join("[%s] %s" % i for i in issues))

    # ------------------------------------------------------------ playback
    def on_space(self, _e):
        if isinstance(self.root.focus_get(), (ttk.Entry, tk.Entry, ttk.Combobox)):
            return
        self.toggle_play()

    def toggle_play(self):
        self.playing = not self.playing
        self.play_btn.config(text="Pause (Space)" if self.playing else "Play (Space)")
        if self.playing:
            if self.clip and self.t >= self.clip["length"] - 1e-6:
                self.t = 0.0
            self.play_started = time.perf_counter()
            self.play_base = self.t
            self.last_t = self.t
        else:
            self.refresh_pose_fields()

    def step(self, direction):
        if isinstance(self.root.focus_get(), (ttk.Entry, tk.Entry, ttk.Combobox)) or not self.clip:
            return
        self.playing = False
        self.play_btn.config(text="Play (Space)")
        self.t = round(max(0.0, min(self.clip["length"], self.t + direction * 1 / 30)), 4)
        self.after_seek()

    def after_seek(self):
        self.refresh_pose_fields()
        self.draw_preview()
        self.draw_timeline()

    def tick(self):
        c = self.clip
        if self.playing and c:
            spd = float(self.speed.get())
            t = self.play_base + (time.perf_counter() - self.play_started) * spd
            if t >= c["length"]:
                if self.loop_prev.get():
                    t %= c["length"]
                    self.play_base = t
                    self.play_started = time.perf_counter()
                    self.last_t = -1e-6
                else:
                    t = c["length"]
                    self.toggle_play()
            for e in c["events"]:
                if self.last_t < e["t"] <= t:
                    self.flash_text = ("%s %s" % (e["name"], e.get("value", "")), time.perf_counter())
            self.last_t = t
            self.t = t
            self.draw_preview()
            self.draw_timeline()
            self.refresh_pose_fields()
        self.status.config(text="t=%.2fs / %.2fs" % (self.t, c["length"] if c else 0))
        self.root.after(16, self.tick)

    # ------------------------------------------------------------- preview
    def load_tex(self, p):
        tex = p.get("texture", "")
        if not tex or not HAVE_PIL:
            return None
        if tex in self.tex_cache:
            return self.tex_cache[tex]
        base = os.path.dirname(self.path) if self.path else HERE
        img = None
        for cand in (tex, tex + ".png"):
            full = cand if os.path.isabs(cand) else os.path.join(base, cand)
            if os.path.isfile(full):
                try:
                    img = Image.open(full).convert("RGBA")
                except Exception:
                    img = None
                break
        self.tex_cache[tex] = img
        return img

    def to_canvas(self, x, y):
        return x * self.view[2] + self.view[0], y * self.view[2] + self.view[1]

    def draw_preview(self):
        cv = self.canvas
        cv.delete("all")
        w, h = max(cv.winfo_width(), 10), max(cv.winfo_height(), 10)
        pose = core.pose_at(self.doc, self.clip, self.t)
        mats, alphas = core.world_matrices(self.doc, pose)
        order = sorted(self.doc["parts"], key=lambda p: p["layer"])
        s = self.view[2]
        ox, oy = self.view[0], self.view[1]
        # grid
        step = 50 * s if s >= 0.5 else 100 * s
        x0 = ox % step
        while x0 < w:
            cv.create_line(x0, 0, x0, h, fill="#e6ebf1")
            x0 += step
        y0 = oy % step
        while y0 < h:
            cv.create_line(0, y0, w, y0, fill="#e6ebf1")
            y0 += step
        cv.create_line(ox, 0, ox, h, fill="#c9d3df")
        cv.create_line(0, oy, w, oy, fill="#c9d3df")
        if HAVE_PIL:
            frame = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        for p in order:
            m = mats[p["id"]]
            a = alphas[p["id"]]
            if a <= 0.001:
                continue
            pw, ph = p["size"]
            # part-image space -> canvas
            cm = core.mat_mul((s, 0, 0, s, ox, oy), m)
            img = self.load_tex(p) if HAVE_PIL else None
            if img is not None:
                sx, sy = img.width / max(pw, 1e-6), img.height / max(ph, 1e-6)
                inv = core.mat_inv(core.mat_mul(cm, (1 / sx, 0, 0, 1 / sy, 0, 0)))
                tr = img.transform((w, h), Image.AFFINE, (inv[0], inv[2], inv[4], inv[1], inv[3], inv[5]), Image.BILINEAR)
                if a < 0.999:
                    tr.putalpha(tr.getchannel("A").point(lambda v: int(v * a)))
                frame = Image.alpha_composite(frame, tr)
            else:
                pts = [core.mat_apply(cm, x, y) for x, y in ((0, 0), (pw, 0), (pw, ph), (0, ph))]
                if HAVE_PIL:
                    col = self.rgb(p.get("color", "#888888")) + (int(255 * a),)
                    ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
                    ImageDraw.Draw(ov).polygon(pts, fill=col, outline=(30, 30, 30, int(255 * a)))
                    frame = Image.alpha_composite(frame, ov)
                else:
                    fill = p.get("color", "#888888") if a > 0.5 else ""
                    cv.create_polygon(*[c for pt in pts for c in pt], fill=fill, outline="#222", stipple="" if a > 0.5 else "gray50")
        if HAVE_PIL:
            self.photo = ImageTk.PhotoImage(frame)
            cv.create_image(0, 0, image=self.photo, anchor=tk.NW)
        # labels + selection
        for p in order:
            m = mats[p["id"]]
            cm = core.mat_mul((s, 0, 0, s, ox, oy), m)
            pw, ph = p["size"]
            cx, cy = core.mat_apply(cm, p["pivot"][0], p["pivot"][1])
            if p["id"] == self.sel_part:
                pts = [core.mat_apply(cm, x, y) for x, y in ((0, 0), (pw, 0), (pw, ph), (0, ph))]
                cv.create_polygon(*[c for pt in pts for c in pt], fill="", outline=PALETTE["accent"], width=2, dash=(4, 3))
                cv.create_oval(cx - 5, cy - 5, cx + 5, cy + 5, outline="#d9534f", width=2)
                cv.create_line(cx - 8, cy, cx + 8, cy, fill="#d9534f")
                cv.create_line(cx, cy - 8, cx, cy + 8, fill="#d9534f")
        cv.create_text(8, 8, anchor=tk.NW, fill=PALETTE["muted"], font=("Consolas", 10),
                       text="%s  t=%.2f  zoom x%.2f%s" % (self.clip_id, self.t, s, "" if HAVE_PIL else "  (no Pillow: textures off)"))
        txt, when = self.flash_text
        if txt and time.perf_counter() - when < 0.6 and self.playing:
            cv.create_text(w / 2, 24, text="▶ " + txt, fill="#d9534f", font=("Segoe UI", 14, "bold"))

    @staticmethod
    def rgb(hexcolor):
        try:
            h = hexcolor.lstrip("#")
            return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))
        except Exception:
            return (136, 136, 136)

    def hit_part(self, cx, cy):
        pose = core.pose_at(self.doc, self.clip, self.t)
        mats, alphas = core.world_matrices(self.doc, pose)
        wx, wy = (cx - self.view[0]) / self.view[2], (cy - self.view[1]) / self.view[2]
        for p in sorted(self.doc["parts"], key=lambda q: -q["layer"]):
            if alphas[p["id"]] < 0.05:
                continue
            lx, ly = core.mat_apply(core.mat_inv(mats[p["id"]]), wx, wy)
            if 0 <= lx <= p["size"][0] and 0 <= ly <= p["size"][1]:
                return p["id"]
        return None

    def pv_down(self, e):
        self.canvas.focus_set()
        if not self.clip:
            return
        hit = self.hit_part(e.x, e.y)
        if hit:
            self.sel_part = hit
            self.tree.selection_set(hit)
        p = core.get_part(self.doc, self.sel_part)
        if not p:
            return
        pose = core.pose_at(self.doc, self.clip, self.t)
        mats, _ = core.world_matrices(self.doc, pose)
        par = mats.get(p.get("parent")) if p.get("parent") else (1, 0, 0, 1, 0, 0)
        pivot_w = core.mat_apply(mats[p["id"]], *p["pivot"])
        self.drag = {"start": (e.x, e.y), "pose": dict(pose[p["id"]]), "parent_inv": core.mat_inv(par),
                     "rot": bool(e.state & 0x0001), "pivot": self.to_canvas(*pivot_w), "pushed": False,
                     "a0": math.atan2(e.y - self.to_canvas(*pivot_w)[1], e.x - self.to_canvas(*pivot_w)[0])}
        self.refresh_part_fields()
        self.refresh_pose_fields()
        self.draw_preview()

    def pv_move(self, e):
        d = self.drag
        if not d or not self.clip:
            return
        if not d["pushed"]:
            if abs(e.x - d["start"][0]) + abs(e.y - d["start"][1]) < 3:
                return
            self.push_undo()
            d["pushed"] = True
        if d["rot"]:
            ang = math.degrees(math.atan2(e.y - d["pivot"][1], e.x - d["pivot"][0]) - d["a0"])
            vals = {"rot": d["pose"]["rot"] + ang}
        else:
            dx, dy = (e.x - d["start"][0]) / self.view[2], (e.y - d["start"][1]) / self.view[2]
            inv = d["parent_inv"]
            lx, ly = inv[0] * dx + inv[2] * dy, inv[1] * dx + inv[3] * dy  # linear part only
            vals = {"x": d["pose"]["x"] + lx, "y": d["pose"]["y"] + ly}
        if self.autokey.get():
            for ch, v in vals.items():
                self.set_key(self.sel_part, ch, round(v, 2), push=False)
            self.draw_timeline()
        else:
            # without auto-key, edit the rest pose instead
            p = core.get_part(self.doc, self.sel_part)
            if "x" in vals:
                p["offset"] = [round(p["offset"][0] + vals["x"] - d["pose"]["x"], 2), round(p["offset"][1] + vals["y"] - d["pose"]["y"], 2)]
                d["pose"]["x"], d["pose"]["y"] = vals["x"], vals["y"]
                d["start"] = (e.x, e.y)
        self.draw_preview()
        self.refresh_pose_fields()

    def pv_up(self, _e):
        if self.drag and self.drag["pushed"]:
            self.refresh_all()
        self.drag = None

    def pan_down(self, e):
        self.pan = (e.x, e.y, self.view[0], self.view[1])

    def pan_move(self, e):
        self.view[0] = self.pan[2] + e.x - self.pan[0]
        self.view[1] = self.pan[3] + e.y - self.pan[1]
        self.draw_preview()

    def pv_wheel(self, e):
        f = 1.15 if e.delta > 0 else 1 / 1.15
        ns = max(0.2, min(12.0, self.view[2] * f))
        f = ns / self.view[2]
        self.view[0] = e.x - (e.x - self.view[0]) * f
        self.view[1] = e.y - (e.y - self.view[1]) * f
        self.view[2] = ns
        self.draw_preview()

    # ------------------------------------------------------------ timeline
    TL_LEFT, TL_TOP, TL_ROW = 130, 24, 20

    def tl_x(self, t):
        w = max(self.tl.winfo_width(), 200)
        return self.TL_LEFT + t / self.clip["length"] * (w - self.TL_LEFT - 12)

    def tl_t(self, x):
        w = max(self.tl.winfo_width(), 200)
        return (x - self.TL_LEFT) / (w - self.TL_LEFT - 12) * self.clip["length"]

    def tl_rows(self):
        rows = [("events", None, None)]
        if self.clip:
            order = {p["id"]: i for i, p in enumerate(self.doc["parts"])}
            for tr in sorted(self.clip["tracks"], key=lambda t: (order.get(t["part"], 99), list(core.CHANNELS).index(t["channel"]))):
                rows.append(("track", tr["part"], tr["channel"]))
        return rows

    def draw_timeline(self):
        cv = self.tl
        cv.delete("all")
        c = self.clip
        if not c:
            return
        w = max(cv.winfo_width(), 200)
        L, T, R = self.TL_LEFT, self.TL_TOP, self.TL_ROW
        # ruler
        step = 0.1
        while c["length"] / step > 40:
            step *= 2 if step < 0.5 else 2.5
        t = 0.0
        while t <= c["length"] + 1e-9:
            x = self.tl_x(t)
            major = abs(t / (step * 5) - round(t / (step * 5))) < 1e-6
            cv.create_line(x, T - (8 if major else 4), x, T, fill="#8895a3")
            if major or step >= 0.5:
                cv.create_text(x + 2, 2, anchor=tk.NW, text="%.1f" % t, fill=PALETTE["muted"], font=("Consolas", 8))
            t += step
        rows = self.tl_rows()
        for i, (kind, part, ch) in enumerate(rows):
            y = T + i * R
            cv.create_rectangle(0, y, w, y + R, fill="#f6f8fb" if i % 2 else "#ffffff", outline="")
            if kind == "events":
                cv.create_text(6, y + R / 2, anchor=tk.W, text="events", fill=PALETTE["muted"], font=("Segoe UI", 9, "italic"))
                for j, e in enumerate(c["events"]):
                    x = self.tl_x(e["t"])
                    sel = self.sel_event == j
                    cv.create_polygon(x, y + 3, x + 6, y + R / 2, x, y + R - 3, x - 6, y + R / 2,
                                      fill="#f0a030" if not sel else "#d9534f", outline="#7a4a00")
                    cv.create_text(x + 8, y + R / 2, anchor=tk.W, text=e["name"], fill="#7a4a00", font=("Segoe UI", 8))
            else:
                bold = part == self.sel_part
                cv.create_text(6, y + R / 2, anchor=tk.W, text="%s.%s" % (part, ch), fill=CH_COLORS[ch],
                               font=("Segoe UI", 9, "bold" if bold else "normal"))
                tr = core.get_track(c, part, ch)
                for j, k in enumerate(tr["keys"] if tr else []):
                    x = self.tl_x(k["t"])
                    sel = self.sel_key == (part, ch, j)
                    cv.create_polygon(x, y + 3, x + 6, y + R / 2, x, y + R - 3, x - 6, y + R / 2,
                                      fill="#222" if sel else CH_COLORS[ch], outline="#222")
        cv.create_line(L, T, L, T + max(len(rows), 8) * R, fill="#c9d3df")
        px = self.tl_x(min(self.t, c["length"]))
        cv.create_line(px, 0, px, T + max(len(rows), 8) * R, fill="#d9534f", width=2)
        cv.create_polygon(px - 5, 0, px + 5, 0, px, 8, fill="#d9534f")

    def tl_down(self, e):
        self.tl.focus_set()
        c = self.clip
        if not c:
            return
        rows = self.tl_rows()
        ri = int((e.y - self.TL_TOP) // self.TL_ROW)
        self.tl_drag = None
        if 0 <= ri < len(rows) and e.x > self.TL_LEFT:
            kind, part, ch = rows[ri]
            if kind == "events":
                for j, ev in enumerate(c["events"]):
                    if abs(self.tl_x(ev["t"]) - e.x) < 8:
                        self.sel_event, self.sel_key = j, None
                        self.tl_drag = ("event", j, False)
                        self.refresh_events()
                        self.draw_timeline()
                        return
            else:
                tr = core.get_track(c, part, ch)
                for j, k in enumerate(tr["keys"] if tr else []):
                    if abs(self.tl_x(k["t"]) - e.x) < 8:
                        self.sel_key, self.sel_event = (part, ch, j), None
                        self.sel_part = part
                        self.tree.selection_set(part)
                        self.tl_drag = ("key", j, False)
                        self.refresh_part_fields()
                        self.refresh_key_fields()
                        self.draw_timeline()
                        return
        if ri < 0 or e.y < self.TL_TOP or True:
            self.sel_key = None
            self.playing = False
            self.play_btn.config(text="Play (Space)")
            self.tl_drag = ("scrub", 0, False)
            self.tl_move(e)

    def tl_move(self, e):
        c = self.clip
        if not c or not self.tl_drag:
            return
        t = max(0.0, min(c["length"], round(self.tl_t(e.x) / SNAP) * SNAP))
        kind, j, pushed = self.tl_drag
        if kind == "scrub":
            self.t = round(t, 4)
            self.after_seek()
            return
        if not pushed:
            self.push_undo()
            self.tl_drag = (kind, j, True)
        if kind == "key":
            self.retime_key(t)
            self.refresh_key_fields()
        else:
            ev = c["events"][self.sel_event]
            ev["t"] = round(t, 4)
            c["events"].sort(key=lambda q: q["t"])
            self.sel_event = c["events"].index(ev)
            self.tl_drag = (kind, self.sel_event, True)
        self.draw_timeline()

    def tl_up(self, _e):
        if self.tl_drag and self.tl_drag[0] == "event":
            self.refresh_events()
        self.tl_drag = None


def main():
    root = tk.Tk()
    path = sys.argv[1] if len(sys.argv) > 1 else None
    App(root, path)
    root.mainloop()


if __name__ == "__main__":
    main()
