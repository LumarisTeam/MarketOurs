#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"

git pull

if [ ! -f ./prod.env ]; then
  echo "错误：未找到 ./prod.env，请先创建该文件再运行。" >&2
  exit 1
fi

sudo docker build -t mo_webapi .

# 停止旧容器后再执行迁移，避免迁移期间仍有旧版本实例写入。
if sudo docker inspect mo_webapi >/dev/null 2>&1; then
  sudo docker stop mo_webapi >/dev/null
fi

if ! bash ./migrate.sh; then
  echo "错误：数据库迁移失败，尝试恢复旧容器。" >&2
  if sudo docker inspect mo_webapi >/dev/null 2>&1; then
    sudo docker start mo_webapi >/dev/null || true
  fi
  exit 1
fi

if sudo docker inspect mo_webapi >/dev/null 2>&1; then
  sudo docker rm mo_webapi >/dev/null
fi

sudo docker run -d --name mo_webapi -p 38080:8080 --env-file ./prod.env mo_webapi:latest
