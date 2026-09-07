# shellcheck shell=bash
# Shared helpers for the Cloud Run scripts. Sourced, not run.

# Read a KEY=VALUE config file WITHOUT executing it.
#
# These scripts used to `source` config.env, which runs whatever is in it. A
# command pasted into that file then executed on every run of every script --
# silently, because a config file is the last place anyone looks for behaviour.
# Parsing it as data makes a stray line an error instead of an action.
load_config() {
  local file="$1" lineno=0 line key value trimmed
  if [[ ! -f "$file" ]]; then
    echo "missing ${file}" >&2
    echo "  cp $(dirname "$file")/config.example.env ${file} && \$EDITOR ${file}" >&2
    return 2
  fi

  while IFS= read -r line || [[ -n "$line" ]]; do
    lineno=$((lineno + 1))
    trimmed="${line#"${line%%[![:space:]]*}"}"
    [[ -z "$trimmed" || "$trimmed" == \#* ]] && continue

    if [[ ! "$trimmed" =~ ^([A-Za-z_][A-Za-z0-9_]*)=(.*)$ ]]; then
      echo "${file}:${lineno} is not a NAME=value setting:" >&2
      echo >&2
      echo "    ${line}" >&2
      echo >&2
      echo "This file is configuration, not a script. Nothing in it runs." >&2
      echo "Remove that line; if it was a command, run it in your shell." >&2
      return 2
    fi

    key="${BASH_REMATCH[1]}"
    value="${BASH_REMATCH[2]}"
    if [[ "$value" =~ ^\"(.*)\"$ ]] || [[ "$value" =~ ^\'(.*)\'$ ]]; then
      value="${BASH_REMATCH[1]}"
    fi
    printf -v "$key" '%s' "$value"
    export "${key?}"
  done < "$file"
}
