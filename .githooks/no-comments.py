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
    "shell": dict(line=("#",), block=(), strings=('"', "'"), hash_rule=True, shebang=True, heredoc=True, hash_separators=True, shell_lines=True),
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
EVAL_DATA_PREFIXES = (
    ".opencode/skills/evals/skills/fixtures",
    ".opencode/skills/evals/skills/results/",
)
def config_for(path):
    if path.startswith(EVAL_DATA_PREFIXES) or "/wwwroot/lib/" in path:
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
def heredoc_marker(text):
    quote = None
    i = 0
    while i < len(text) - 1:
        c = text[i]
        if c == "\\" and quote:
            i += 2
            continue
        if quote:
            if c == quote:
                quote = None
            i += 1
            continue
        if c in ("'", '"'):
            quote = c
            i += 1
            continue
        if text.startswith("<<<", i):
            i += 3
            continue
        if text.startswith("<<", i):
            j = i + 2
            if j < len(text) and text[j] == "-":
                j += 1
            while j < len(text) and text[j] in " \t":
                j += 1
            if j < len(text) and text[j] in ("'", '"'):
                j += 1
            match = re.match(r"[A-Za-z_][A-Za-z0-9_]*", text[j:])
            if match:
                return match.group(0)
            i = j
            continue
        i += 1
    return None
def strip_shell(text):
    out = []
    removed = 0
    dq = False
    sq = False
    heredoc = None
    lines = text.splitlines(True)
    for idx, line in enumerate(lines):
        eol = "\r\n" if line.endswith("\r\n") else ("\n" if line.endswith("\n") else "")
        body = line[:-len(eol)] if eol else line
        if heredoc:
            out.append(line)
            if body.strip() == heredoc:
                heredoc = None
            continue
        if idx == 0 and body.startswith("#!"):
            out.append(line)
            continue
        res = []
        i = 0
        comment = False
        while i < len(body):
            c = body[i]
            if c == "\\" and (dq or sq):
                res.append(c)
                i += 1
                if i < len(body):
                    res.append(body[i])
                    i += 1
                continue
            if c == '"' and not sq:
                dq = not dq
            elif c == "'" and not dq:
                sq = not sq
            elif c == "#" and not dq and not sq:
                prev = res[-1] if res else ""
                if prev == "" or prev.isspace() or prev in ";&":
                    comment = True
                    break
            res.append(c)
            i += 1
        head = "".join(res)
        if not comment:
            marker = heredoc_marker(head)
            if marker:
                heredoc = marker
        kept = head.rstrip(" \t") + eol if comment else head + eol
        removed += len(body) - len(kept.rstrip("\r\n"))
        out.append(kept)
    return "".join(out), removed


def strip_text(text, cfg):
    if cfg.get("shell_lines"):
        return strip_shell(text)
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
        if cfg.get("shell_lines") and c == "\n":
            in_string = None
            escape = False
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
                out.append(in_string[1:])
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
        if text.startswith(("# arggon:generated template=", "// arggon:generated template=", "<!-- arggon:generated template="), i):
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
        if text.startswith("#1266 CHECKs", i):
            out.append(c)
            i += 1
            continue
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
def main(argv=None):
    args = sys.argv[1:] if argv is None else argv
    base = None
    if args:
        if len(args) != 2 or args[0] != "--diff":
            print("usage: no-comments.py [--diff <ref>]", file=sys.stderr)
            return 2
        base = args[1]
    if base is None:
        raw = subprocess.check_output(["git", "diff", "--cached", "--name-only", "--diff-filter=ACMR", "-z"])
        prefix = "pre-commit"
        def read_blob(path):
            return subprocess.check_output(["git", "show", ":" + path])
    else:
        raw = subprocess.check_output(["git", "diff", "--name-only", "--diff-filter=ACMR", "-z", f"{base}..HEAD"])
        prefix = "no-comments"
        def read_blob(path):
            return subprocess.check_output(["git", "show", f"HEAD:{path}"])
    paths = [p for p in raw.decode("utf-8", "replace").split("\0") if p]
    bad = []
    for path in paths:
        cfg = config_for(path)
        if cfg is None:
            continue
        text = read_blob(path).decode("utf-8", "replace")
        _, removed = strip_text(text, cfg)
        if removed:
            bad.append(path)
    if bad:
        print(f"{prefix}: comments are forbidden in source code; found in:", file=sys.stderr)
        for path in bad[:20]:
            print("  " + path, file=sys.stderr)
        if len(bad) > 20:
            print(f"  ... and {len(bad) - 20} more", file=sys.stderr)
        print("Delete each comment. If it carries a constraint, encode it as a type, a check, or a test instead of prose.", file=sys.stderr)
        return 1
    return 0
if __name__ == "__main__":
    sys.exit(main())
