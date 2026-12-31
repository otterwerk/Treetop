"""Writes the release notes from the pull requests merged since the previous release.

Usage: release_notes.py VERSION PREVIOUS_TAG_OR_EMPTY "The first line." ["Another line." ...]
The lines come first in the notes; {version} in them becomes the version.
Needs git history and tags, and GH_TOKEN + GITHUB_REPOSITORY for the gh CLI.
Each pull request becomes one entry: its title in bold and the first plain paragraph of its
description (or its "Release note" section, if it has one).
The sentences of a "Release note" section are also what the app itself shows about the version: write one short sentence
for people there, and its German in a line that starts with "Deutsch:". Pull requests without one stay out of the app. Titles that start with Fix go under "Fixes", the rest under "What's new".
The attribution lines and the project link are never copied.
"""
import json
import os
import re
import subprocess
import sys

version, prev = sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else ""
repo = os.environ["GITHUB_REPOSITORY"]


def run(*args):
    return subprocess.run(args, capture_output=True, text=True, check=True).stdout


rng = [f"{prev}..HEAD"] if prev else ["HEAD"]
numbers = []
for sha in run("git", "log", *rng, "--format=%H").split():
    # Also finds pull requests that were merged into another pull request's branch.
    for pr in json.loads(run("gh", "api", f"repos/{repo}/commits/{sha}/pulls")):
        if pr["number"] not in numbers:
            numbers.append(pr["number"])

SKIP_START = ("http", "**Also", "**Part of", "**This branch", "<!--", "_Requested", "---", "_Generated", "|", "```")


def note(body):
    """The sentence for people and its German, or None."""
    m = re.search(r"^#{1,4}\s*Release notes?\s*\n+(.*?)(?=^#{1,4}\s|^---\s*$|^🤖|\Z)", (body or "").replace("\r", ""), re.S | re.M | re.I)
    if not m:
        return None
    english, _, german = re.sub(r"\s*\n\s*", " ", m[1].strip()).partition("Deutsch:")
    return (english.strip(), german.strip()) if english.strip() else None


def summary(body):
    body = body or ""
    # A "Release note" section in the description wins over the first paragraph.
    if note(body):
        return note(body)[0]
    for block in re.split(r"\n\s*\n", body.replace("\r", "")):
        block = block.strip()
        if not block or block.startswith("#") or block.startswith(SKIP_START) or block.startswith(("- ", "* ")):
            continue
        block = re.sub(r"\[([^\]]+)\]\([^)]*\)", r"\1", block)
        block = re.sub(r"\s*\n\s*", " ", block)
        block = re.sub(r",? as in the approved mockup", "", block)
        return block if len(block) <= 400 else block[:400].rsplit(" ", 1)[0] + "…"
    return ""


new, fixes, news, fixed = [], [], [], []
for n in sorted(numbers):
    pr = json.loads(run("gh", "api", f"repos/{repo}/pulls/{n}"))
    if not pr.get("merged_at") or re.match(r"(Release|Merge|Bump)\b", pr["title"]):
        continue
    text = f"- **{pr['title']}** (#{n})"
    s = summary(pr["body"])
    if s:
        text += f"  \n  {s}"
    is_fix = re.match(r"(Fix|Bring back)\b", pr["title"])
    (fixes if is_fix else new).append(text)
    if n := note(pr["body"]):
        (fixed if is_fix else news).append({"en": n[0], "de": n[1]})

out = []
for line in sys.argv[3:]:
    out += [line.replace("{version}", version), ""]
if new:
    out += ["## What's new", "", *new, ""]
if fixes:
    out += ["## Fixes", "", *fixes, ""]
if prev:
    out += [f"Full list of changes: https://github.com/{repo}/compare/{prev}...v{version}"]
# For the app. The newest first, as it shows three of them. GitHub doesn't show a comment.
if news or fixed:
    out += ["", "<!-- news " + json.dumps(news[::-1] + fixed[::-1], ensure_ascii=False).replace(">", "\\u003e") + " -->"]
print("\n".join(out))
