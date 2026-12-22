#!/bin/bash
# Flags hard-rule violations of unity_coding_conventions.md in our own C# files.
# As a hook: reads the edited file from stdin JSON. By hand: pass files as arguments.
# Exit 2 sends the findings back to Claude.

if [ $# -gt 0 ]; then
  files=("$@")
else
  files=("$(jq -r '.tool_input.file_path // empty')")
fi

found=0

report() { # file, matching lines, message
  [ -z "$2" ] && return
  found=1
  printf '%s\n%s\n  -> %s\n' "$1" "$2" "$3" >&2
}

for file in "${files[@]}"; do
  case "$file" in
    *Assets/Scripts/*.cs | *Assets/Tests/*.cs) ;;
    *) continue ;;
  esac
  [ -f "$file" ] || continue

  code=$(sed 's|//.*||' "$file") # ignore line comments, keep line numbers
  match() { grep -nE "$1" <<<"$code"; }

  # [UnityTest] methods have to return IEnumerator, so tests may name it.
  coroutine='\b(IEnumerator|StartCoroutine)\b'
  case "$file" in
    *Assets/Tests/*) coroutine='\bStartCoroutine\b' ;;
  esac

  report "$file" "$(match "$coroutine")" "No coroutines: use UniTask"
  report "$file" "$(match '\bFindObjects?OfType\b')" "No FindObjectOfType: use an inspector reference or Init(args)"
  report "$file" "$(match '\bSendMessage(Upwards)?\(')" "No SendMessage: call the method directly"
  report "$file" "$(match '\bResources\.Load')" "Never use Resources.Load"
  report "$file" "$(match 'using DG\.Tweening')" "No DOTween: use PrimeTween"
  report "$file" "$(match '\bInput\.(Get|mouse|touch|anyKey)')" "No legacy Input: use the Input System"
  report "$file" "$(match '^[[:space:]]*public[[:space:]]+[^(={;]+[[:space:]]+[A-Za-z_0-9]+[[:space:]]*(=[^>]|;)' | grep -vE '\b(const|event)\b')" "No public fields: use [SerializeField] private or a property"

  if ! grep -qE '^[[:space:]]*namespace[[:space:]]+LaserSlice(\.[A-Za-z.]+)?[[:space:]]*(\{.*)?$' <<<"$code"; then
    report "$file" "  (whole file)" "Types need a block-scoped LaserSlice.<Folder> namespace"
  fi
done

[ "$found" -eq 0 ] || exit 2
