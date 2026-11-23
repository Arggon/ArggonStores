#!/usr/bin/env python3
import os
import re
import subprocess
import sys

HELPERS = {
    "slash": dict(line=("//",), block=(("/*", "*/"),), strings=('"', "'", "`"), regex=True),
    "hash": dict(line=("#",), block=(), strings=('"', "'"), hash_rule=True),
    "dash": dict(line=("--",), block=(("/*", "*/"),), strings=("'", '"', "`"), dollar=True),
    "xml": dict(line=(), block=(("<!--", "-->"),), strings=('"', "'")),
    "razor": dict(line=("//",), block=(("/*", "*/"), ("@*", "*@"), ("<!--", "-->")), strings=('"', "'", "`"), regex=True),
    "shell": dict(line=("#",), block=(), strings=('"', "'"), hash_rule=True, shebang=True, heredoc=True, hash_separators=True),
    "css": dict(line=(), block=(("/*", "*/"),), strings=('"', "'"), legal_banners=True),
    "py": dict(line=("#",), block=(), strings=('"', "'"), hash_rule=True, triple=True, shebang=True),
    "ps": dict(line=("#",), block=(("<#", "#>"),), strings=('"', "'"), hash_rule=True),
    "jsonc": dict(line=("//",), block=(("/*", "*/"),), strings=('"',)),
    "bicep": dict(line=("//",), block=(("/*", "*/"),), strings=('"', "'")),
    "hash_xml": dict(line=("#",), block=(("<!--", "-->"),), strings=('"', "'"), hash_rule=True),
    "csharp": dict(line=("//",), block=(("/*", "*/"),), strings=('"', "'"), csharp=True),
}

BY_EXT = {
    ".js": "slash", ".mjs": "slash", ".ts": "slash", ".tsx": "slash",
    ".razor": "razor", ".css": "css", ".bicep": "bicep", ".jsonc": "jsonc",
    ".sql": "dash", ".yml": "hash", ".yaml": "hash", ".ps1": "ps", ".py": "py",
    ".sh": "shell", ".bash": "shell", ".dockerfile": "hash", ".http": "hash", ".txt": "hash",
    ".csproj": "xml", ".runsettings": "xml", ".html": "xml", ".props": "xml",
    ".targets": "xml", ".slnx": "xml", ".xml": "xml", ".lock": "hash", ".cs": "csharp",
}

KNOWN_NOEXT = {".editorconfig", ".gitattributes", ".gitignore", ".zcodeignore",
               ".dockerignore", ".prettierignore", "CODEOWNERS", "Dockerfile"}


def config_for(path):
    if "/wwwroot/lib/" in path:
        return None
    name = os.path.basename(path)
    ext = os.path.splitext(name)[1].lower()
    if name.lower().endswith(".dockerfile"):
        return HELPERS["hash"]
    if name in (".editorconfig", "CODEOWNERS"):
        return HELPERS["hash_xml"]
    if name in KNOWN_NOEXT:
        return HELPERS["hash"]
    if ext == "":
        return None
    key = BY_EXT.get(ext)
    return HELPERS[key] if key else None


def strip_text(text, cfg):
    line_toks = cfg.get("line", ())
    block_toks = cfg.get("block", ())
    strings = cfg.get("strings", ())
    out = []
    i, n = 0, len(text)
    in_string = None
    verbatim = False
    escape = False
    in_block = None
    in_regex = False
    regex_escape = False
    heredoc = None
    heredoc_indent = False
    pending_heredoc = None
    removed = 0

    def prev_nonspace():
        j = i - 1
        while j >= 0 and text[j] in " \t\r\n":
            j -= 1
        return text[j] if j >= 0 else None

    while i < n:
        if heredoc:
            j = text.find("\n", i)
            if j < 0:
                out.append(text[i:])
                break
            body = text[i:j]
            if (body.lstrip("\t") if heredoc_indent else body) == heredoc:
                heredoc = None
            out.append(text[i:j + 1])
            i = j + 1
            continue
        c = text[i]
        if in_string:
            out.append(c)
            if escape:
                escape = False
            elif c == "\\" and not verbatim:
                escape = True
            elif text.startswith(in_string, i):
                if len(in_string) == 1 and text.startswith(in_string * 2, i):
                    out.append(c)
                    i += 2
                    continue
                i += len(in_string)
                in_string = None
                continue
            i += 1
            continue
        if in_block:
            if text.startswith(in_block[1], i):
                i += len(in_block[1])
                in_block = None
            else:
                if c == "\n":
                    out.append("\n")
                i += 1
            removed += 1
            continue
        if in_regex:
            out.append(c)
            if regex_escape:
                regex_escape = False
            elif c == "\\":
                regex_escape = True
            elif c == "/":
                in_regex = False
            i += 1
            continue
        if text.startswith(("# arggon:generated template=", "<!-- arggon:generated template="), i):
            j = text.find("\n", i)
            j = n if j < 0 else j + 1
            out.append(text[i:j])
            i = j
            continue
        if cfg.get("legal_banners") and text.startswith("/*!", i):
            j = text.find("*/", i + 3)
            j = n - 2 if j < 0 else j
            out.append(text[i:j + 2])
            i = j + 2
            continue
        if cfg.get("shebang") and i == 0 and text.startswith("#!"):
            j = text.find("\n")
            j = n if j < 0 else j + 1
            out.append(text[:j])
            i = j
            continue
        if cfg.get("heredoc") and c == "<" and text.startswith("<<", i) and not text.startswith("<<<", i):
            m = re.match(r"<<-?\s*(?:['\"]?)([A-Za-z_][A-Za-z0-9_]*)(?:['\"]?)", text[i:])
            if m:
                pending_heredoc = (m.group(1), text.startswith("<<-", i))
        matched = False
        for tok in line_toks:
            if not text.startswith(tok, i):
                continue
            if cfg.get("hash_rule") and i > 0 and not text[i - 1].isspace():
                if not (cfg.get("hash_separators") and text[i - 1] in ";&"):
                    continue
            if tok == "#" and cfg.get("hash_rule") and i > 0 and text[i - 1] in "{$(`:":
                continue
            j = text.find("\n", i)
            removed += (n if j < 0 else j) - i
            i = n if j < 0 else j
            matched = True
            break
        if matched:
            continue
        for op, cl in block_toks:
            if text.startswith(op, i):
                in_block = (op, cl)
                removed += 1
                i += len(op)
                matched = True
                break
        if matched:
            continue
        if cfg.get("regex") and c == "/":
            p = prev_nonspace()
            if p is None or p in "=([{,:;!&|?+*":
                in_regex = True
                out.append(c)
                i += 1
                continue
        if cfg.get("dollar") and c == "$":
            m = re.match(r"\$([A-Za-z_][A-Za-z0-9_]*)?\$", text[i:])
            if m:
                delim = m.group(0)
                j = text.find(delim, i + len(delim))
                j = n if j < 0 else j + len(delim)
                inner = text[i + len(delim):j - len(delim)] if j < n else text[i + len(delim):]
                sub = dict(cfg)
                sub["dollar"] = False
                stripped, rem = strip_text(inner, sub)
                out.append(delim + stripped + (delim if j < n else ""))
                removed += rem
                i = j
                continue
        if cfg.get("triple") and text.startswith(('"""', "'''"), i):
            in_string = text[i:i + 3]
            verbatim = True
            out.append(in_string)
            i += 3
            continue
        if cfg.get("csharp"):
            m = re.match(r'(?:\$+|@)?"""', text[i:])
            if m:
                in_string = '"""'
                verbatim = True
                out.append(m.group(0))
                i += len(m.group(0))
                continue
            m = re.match(r'(?:@\$|\$@|@|\$)"', text[i:])
            if m:
                in_string = '"'
                verbatim = m.group(0).startswith("@")
                out.append(m.group(0))
                i += len(m.group(0))
                continue
        if c in strings:
            in_string = c
            verbatim = False
            out.append(c)
            i += 1
            continue
        out.append(c)
        if c == "\n" and pending_heredoc:
            heredoc, heredoc_indent = pending_heredoc
            pending_heredoc = None
        i += 1
    return "".join(out), removed


def main():
    raw = subprocess.check_output(["git", "diff", "--cached", "--name-only", "--diff-filter=ACMR", "-z"])
    paths = [p for p in raw.decode("utf-8", "replace").split("\0") if p]
    bad = []
    for path in paths:
        cfg = config_for(path)
        if cfg is None:
            continue
        blob = subprocess.check_output(["git", "show", ":" + path])
        text = blob.decode("utf-8", "replace")
        _, removed = strip_text(text, cfg)
        if removed:
            bad.append(path)
    if bad:
        print("pre-commit: comments are forbidden in code; found in:", file=sys.stderr)
        for path in bad[:20]:
            print("  " + path, file=sys.stderr)
        if len(bad) > 20:
            print(f"  ... and {len(bad) - 20} more", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
