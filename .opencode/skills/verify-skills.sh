#!/usr/bin/env bash
set -u
script_path="${BASH_SOURCE[0]}"
script_dir=$(CDPATH= cd -- "$(dirname -- "$script_path")" && pwd)
repo_root=$(dirname -- "$(dirname -- "$script_dir")")
skills_dir="$repo_root/.opencode/skills"
agents_file="$repo_root/AGENTS.md"
hash_char=$(printf '\043')
pass_count=0
fail_count=0
found_count=0
trim_value() {
  trimmed="$1"
  while [ -n "$trimmed" ]; do
    first_char="${trimmed:0:1}"
    case "$first_char" in
      ' '|$'\t'|$'\r'|'"'|"'") trimmed="${trimmed:1}" ;;
      *) break ;;
    esac
  done
  while [ -n "$trimmed" ]; do
    value_len=$(printf '%s' "$trimmed" | wc -c)
    value_len=$(printf '%s' "$value_len" | tr -d ' \t')
    last_index=$((value_len - 1))
    last_char="${trimmed:last_index:1}"
    case "$last_char" in
      ' '|$'\t'|$'\r'|'"'|"'") trimmed="${trimmed:0:last_index}" ;;
      *) break ;;
    esac
  done
  printf '%s' "$trimmed"
}
string_length() {
  len_value=$(printf '%s' "$1" | wc -c)
  printf '%s' "$len_value" | tr -d ' \t'
}
add_reason() {
  if [ -n "$reasons" ]; then
    reasons="$reasons; $1"
  else
    reasons="$1"
  fi
}
if [ ! -d "$skills_dir" ]; then
  printf 'FAIL: skills directory missing: %s\n' "$skills_dir"
fi
for skill_path in "$skills_dir"/*; do
  if [ ! -d "$skill_path" ]; then
    continue
  fi
  case "$(basename -- "$skill_path")" in
    evals|research) continue ;;
  esac
  skill_name=$(basename -- "$skill_path")
  found_count=$((found_count + 1))
  skill_file="$skill_path/SKILL.md"
  reasons=""
  if [ ! -f "$skill_file" ]; then
    add_reason "missing SKILL.md"
  else
    name_raw=$(head -n 15 -- "$skill_file" | grep -m 1 '^name:' || true)
    name_value=$(printf '%s' "$name_raw" | cut -d ':' -f 2-)
    name_value=$(trim_value "$name_value")
    if [ -z "$name_value" ]; then
      add_reason "missing frontmatter name"
    elif [ "$name_value" != "$skill_name" ]; then
      add_reason "frontmatter name '$name_value' != directory '$skill_name'"
    fi
    desc_raw=$(head -n 15 -- "$skill_file" | grep -m 1 '^description:' || true)
    desc_value=$(printf '%s' "$desc_raw" | cut -d ':' -f 2-)
    desc_value=$(trim_value "$desc_value")
    desc_len=$(string_length "$desc_value")
    if [ -z "$desc_value" ]; then
      add_reason "missing description"
    else
      if [ "$desc_len" -lt 40 ]; then
        add_reason "description too short ($desc_len chars)"
      fi
      desc_lower=$(printf '%s' "$desc_value" | tr 'A-Z' 'a-z')
      case "$desc_lower" in
        *"use when"*) ;;
        *) add_reason "description lacks 'use when'" ;;
      esac
    fi
    while IFS= read -r link_entry; do
      link_target="${link_entry:2}"
      link_target="${link_target%)}"
      if [ "${link_target:0:1}" = "<" ]; then
        link_target="${link_target:1}"
      fi
      case "$link_target" in
        *'>') link_target="${link_target%>}" ;;
      esac
      link_target=$(printf '%s' "$link_target" | cut -d "$hash_char" -f 1)
      if [ -z "$link_target" ]; then
        continue
      fi
      case "$link_target" in
        http://*|https://*|mailto:*) continue ;;
      esac
      if [ ! -e "$skill_path/$link_target" ]; then
        add_reason "broken link: $link_target"
      fi
    done < <(grep -oE '\]\([^)[:space:]]+\)' -- "$skill_file" || true)
    line_count=$(wc -l < "$skill_file" | tr -d ' ')
    if [ "$line_count" -gt 200 ]; then
      add_reason "SKILL.md has $line_count lines (>200)"
    fi
  fi
  if [ ! -f "$agents_file" ]; then
    add_reason "AGENTS.md missing"
  elif ! grep -F -q -- "$skill_name" "$agents_file"; then
    add_reason "skill not indexed in AGENTS.md"
  fi
  if [ -z "$reasons" ]; then
    pass_count=$((pass_count + 1))
    printf 'PASS: %s\n' "$skill_name"
  else
    fail_count=$((fail_count + 1))
    printf 'FAIL: %s - %s\n' "$skill_name" "$reasons"
  fi
done
printf 'PASS: %s FAIL: %s\n' "$pass_count" "$fail_count"
if [ "$found_count" -eq 0 ]; then
  exit 1
fi
if [ "$fail_count" -gt 0 ]; then
  exit 1
fi
exit 0
