#!/usr/bin/env bash
# Runs on the GitHub runner: starts the Unity Docker image and writes ci-out/summary.txt.
set -u
mkdir -p ci-out
S=ci-out/summary.txt
echo "commit ${GITHUB_SHA:-local}  $(date -u '+%Y-%m-%d %H:%M UTC')" > "$S"
if [ -z "${UNITY_LICENSE:-}" ] && [ -z "${UNITY_SERIAL:-}" ]; then
  echo "RESULT NO_LICENSE: add the repository secrets UNITY_LICENSE, UNITY_EMAIL and UNITY_PASSWORD" | tee -a "$S"
  exit 1
fi
docker pull -q "$UNITY_IMAGE" || { echo "RESULT DOCKER_PULL_FAILED" | tee -a "$S"; exit 1; }
docker run --rm -v "$PWD:/ws" -w /ws \
  -e UNITY_LICENSE -e UNITY_EMAIL -e UNITY_PASSWORD -e UNITY_SERIAL \
  "$UNITY_IMAGE" bash /ws/.github/unity/in-docker.sh
cat "$S"
