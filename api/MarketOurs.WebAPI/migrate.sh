#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"

ENV_FILE="${ENV_FILE:-./prod.env}"
IMAGE="${IMAGE:-mo_webapi:latest}"

if [ ! -f "$ENV_FILE" ]; then
  echo "错误：未找到 ${ENV_FILE}，请先创建该文件再运行。" >&2
  exit 1
fi

read_env_var() {
  local key="$1"
  awk -v key="$key" '
    /^[[:space:]]*#/ { next }
    {
      line = $0
      sub(/\r$/, "", line)
      if (index(line, key "=") == 1) {
        print substr(line, length(key) + 2)
        exit
      }
    }
  ' "$ENV_FILE"
}

extract_database_name() {
  printf '%s' "$1" | tr ';' '\n' | awk '
    {
      line = $0
      sub(/\r$/, "", line)
      lower = tolower(line)
      if (lower ~ /^[[:space:]]*database[[:space:]]*=/ || lower ~ /^[[:space:]]*initial catalog[[:space:]]*=/) {
        sub(/^[^=]*=/, "", line)
        gsub(/^[[:space:]]+|[[:space:]]+$/, "", line)
        gsub(/^["\047]|["\047]$/, "", line)
        print line
        exit
      }
    }
  '
}

sql_connection="$(read_env_var SQL)"
database_name="${CONFIRM_DB:-$(extract_database_name "$sql_connection")}"

if [ -z "$database_name" ]; then
  echo "错误：无法从 $ENV_FILE 的 SQL 连接串中解析数据库名，请检查 SQL=... 配置或设置 CONFIRM_DB。" >&2
  exit 1
fi

if [ -n "${DOCKER_CMD:-}" ]; then
  read -r -a docker_cmd <<< "$DOCKER_CMD"
elif docker info >/dev/null 2>&1; then
  docker_cmd=(docker)
else
  docker_cmd=(sudo docker)
fi

echo "正在执行数据库迁移（镜像：${IMAGE}，数据库：${database_name}）..."
"${docker_cmd[@]}" run --rm \
  --env-file "$ENV_FILE" \
  "$IMAGE" \
  school-migrate tighten \
  --postgres-env SQL \
  --confirm "$database_name"

echo "数据库迁移完成。"
