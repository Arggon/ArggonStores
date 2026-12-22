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
    "yaml": dict(line=("#",), block=(), strings=('"', "'"), hash_rule=True, yaml=True),
    "csharp": dict(line=("//",), block=(("/*", "*/"),), strings=('"', "'"), csharp=True),
}
BY_EXT = {
    ".js": "slash", ".mjs": "slash", ".ts": "slash", ".tsx": "slash",
    ".razor": "razor", ".css": "css", ".bicep": "bicep", ".jsonc": "jsonc",
    ".sql": "dash", ".yml": "yaml", ".yaml": "yaml", ".ps1": "ps", ".py": "py",
    ".sh": "shell", ".bash": "shell", ".dockerfile": "hash", ".http": "hash", ".txt": "hash",
    ".csproj": "xml", ".runsettings": "xml", ".html": "xml", ".props": "xml",
    ".targets": "xml", ".slnx": "xml", ".xml": "xml", ".lock": "hash", ".cs": "csharp",
}
HEREDOC_RE = re.compile(r"<<-?\s*(?:['\"]?)([A-Za-z_][A-Za-z0-9_]*)(?:['\"]?)")
SHELL_HEREDOC_RE = re.compile(r"<<(-?)\s*(?:(['\"])([A-Za-z_][A-Za-z0-9_]*)\2|\\?([A-Za-z_][A-Za-z0-9_]*))")
DOLLAR_RE = re.compile(r"\$([A-Za-z_][A-Za-z0-9_]*)?\$")
CSHARP_RAW_RE = re.compile(r'(?:\$+|@)?"""')
CSHARP_STR_RE = re.compile(r'(?:@\$|\$@|@|\$)"')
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
def strip_shell(text):
    out = []
    removed = 0
    ctx = [{"type": "top"}]
    heredocs = []
    heredoc = None
    cont_prev = None
    lines = text.splitlines(True)
    for idx, line in enumerate(lines):
        eol = "\r\n" if line.endswith("\r\n") else ("\n" if line.endswith("\n") else "")
        body = line[:-len(eol)] if eol else line
        if heredoc is not None:
            marker, indent = heredoc
            out.append(line)
            check_body = body.lstrip("\t") if indent else body
            if check_body == marker:
                heredoc = heredocs.pop(0) if heredocs else None
            continue
        if idx == 0 and body.startswith("#!"):
            out.append(line)
            continue
        res = []
        i = 0
        n = len(body)
        comment = False
        line_cont = None
        while i < n:
            top = ctx[-1]
            t = top["type"]
            c = body[i]
            if t == "sq":
                res.append(c)
                if c == "'":
                    ctx.pop()
                i += 1
                continue
            if t == "ansi_sq":
                if c == "\\":
                    res.append(c)
                    i += 1
                    if i < n:
                        res.append(body[i])
                        i += 1
                    continue
                res.append(c)
                if c == "'":
                    ctx.pop()
                i += 1
                continue
            if t in ("dq", "dq_param"):
                if c == "\\":
                    res.append(c)
                    i += 1
                    if i < n:
                        res.append(body[i])
                        i += 1
                    continue
                if body.startswith("$(", i):
                    res.append("$(")
                    ctx.append({"type": "cmd", "parens": 0})
                    i += 2
                    continue
                if body.startswith("${", i):
                    res.append("${")
                    ctx.append({"type": "dq_param", "braces": 0})
                    i += 2
                    continue
                if t == "dq_param":
                    if body.startswith("$'", i):
                        res.append("$'")
                        ctx.append({"type": "ansi_sq"})
                        i += 2
                        continue
                    if c == "{":
                        top["braces"] += 1
                    elif c == "}":
                        if top["braces"] == 0:
                            ctx.pop()
                        else:
                            top["braces"] -= 1
                    elif c == '"':
                        ctx.append({"type": "dq"})
                    res.append(c)
                    i += 1
                    continue
                res.append(c)
                if c == '"':
                    ctx.pop()
                i += 1
                continue
            if c == "\\":
                if i + 1 == n:
                    prev_ch = res[-1] if res else (cont_prev if cont_prev is not None else "")
                    line_cont = prev_ch
                    res.append(c)
                    i += 1
                    break
                res.append(c)
                res.append(body[i + 1])
                i += 2
                continue
            if body.startswith("$'", i):
                res.append("$'")
                ctx.append({"type": "ansi_sq"})
                i += 2
                continue
            if c == "'":
                res.append(c)
                ctx.append({"type": "sq"})
                i += 1
                continue
            if c == '"':
                res.append(c)
                ctx.append({"type": "dq"})
                i += 1
                continue
            if body.startswith("$(", i):
                res.append("$(")
                ctx.append({"type": "cmd", "parens": 0})
                i += 2
                continue
            if body.startswith("${", i):
                res.append("${")
                ctx.append({"type": "param", "braces": 0})
                i += 2
                continue
            if t == "cmd":
                if c == "(":
                    top["parens"] += 1
                elif c == ")":
                    if top["parens"] == 0:
                        ctx.pop()
                    else:
                        top["parens"] -= 1
            elif t == "param":
                if c == "{":
                    top["braces"] += 1
                elif c == "}":
                    if top["braces"] == 0:
                        ctx.pop()
                    else:
                        top["braces"] -= 1
            if t in ("top", "cmd") and c == "#":
                prev = res[-1] if res else (cont_prev if i == 0 and cont_prev is not None else "")
                if prev == "" or prev.isspace() or prev in ";&":
                    comment = True
                    break
            if t in ("top", "cmd") and c == "<" and body.startswith("<<", i) and not body.startswith("<<<", i):
                m = SHELL_HEREDOC_RE.match(body, i)
                if m:
                    marker = m.group(3) or m.group(4)
                    heredocs.append((marker, m.group(1) == "-"))
                    res.append(m.group(0))
                    i += len(m.group(0))
                    continue
            res.append(c)
            i += 1
        cont_prev = line_cont
        head = "".join(res)
        if heredocs and line_cont is None:
            heredoc = heredocs.pop(0)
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
            m = HEREDOC_RE.match(text, i)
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
            m = DOLLAR_RE.match(text, i)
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
            m = CSHARP_RAW_RE.match(text, i)
            if m:
                in_string = '"""'
                verbatim = True
                out.append(m.group(0))
                i += len(m.group(0))
                continue
            m = CSHARP_STR_RE.match(text, i)
            if m:
                in_string = '"'
                verbatim = m.group(0).startswith("@")
                out.append(m.group(0))
                i += len(m.group(0))
                continue
        if c in strings:
            if cfg.get("yaml") and c == "'" and i > 0 and text[i - 1].isalnum():
                out.append(c)
                i += 1
                continue
            in_string = c
            verbatim = bool(cfg.get("yaml") and c == "'")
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
