"""PreToolUse hook for Bash: refuses command shapes that make Claude Code ask the user
about reading outside the working directory. Claude gets the reason and rewrites the command."""
import json
import re
import sys


def visible_code(command):
    """The command without heredoc bodies (quoted delimiter) and single quoted text, the shell doesn't expand those"""
    command = re.sub(r"<<-?\s*(['\"])(\w+)\1([^\n]*)\n.*?\n\s*\2(?=\n|$)", r"\3", command, flags=re.S)
    result, quote, i = [], None, 0
    while i < len(command):
        char = command[i]
        if quote == "'":
            if char == "'":
                quote = None
        elif char == "\\":
            i += 1
        elif char == "'" and quote is None:
            quote = "'"
        elif char == '"':
            quote = None if quote == '"' else '"'
        else:
            result.append(char)
        i += 1
    return "".join(result)


CHECKS = [
    (r"(^|[;&|(\n])\s*(cd|pushd)(\s|$)", "cd"),
    (r"(^|[\s=:/])\.\.(/|\s|$)", "../"),
    (r"`", "backticks"),
    (r"[<>]\(", "<(...)"),
    (r"\$\(", "$(...)"),
    (r"\$\{?[A-Za-z_]", "$variables"),
    (r"(^|[\s=])(~|/tmp)(/|\s|$)", "~ or /tmp"),
]

code = visible_code(json.load(sys.stdin).get("tool_input", {}).get("command", ""))
found = [name for pattern, name in CHECKS if re.search(pattern, code)]
if found:
    print(json.dumps({"hookSpecificOutput": {
        "hookEventName": "PreToolUse",
        "permissionDecision": "deny",
        "permissionDecisionReason": "Not run: uses " + ", ".join(found) + ", which makes the user get an 'outside working directory' prompt. "
        "Use literal paths relative to the project root, or the Read/Grep/Glob/Edit tools (find the file with Grep first, then Read it).",
    }}))
