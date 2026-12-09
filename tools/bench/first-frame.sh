#!/bin/sh
# SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
# SPDX-License-Identifier: GPL-3.0-or-later
set -eu

if [ $# -lt 1 ]; then
    echo "usage: first-frame.sh <vpn-manager binary> [runs] [display]" >&2
    exit 2
fi

app=$1
runs=${2:-10}
display=${3:-:99}
timeout_ns=10000000000

Xvfb "$display" -screen 0 1280x800x24 >/dev/null 2>&1 &
xvfb_pid=$!
trap 'kill "$xvfb_pid" 2>/dev/null || true' EXIT INT TERM
sleep 0.3

export DISPLAY="$display"
export VPN_MANAGER_FRAME_TRACE=1

i=0
while [ "$i" -lt "$runs" ]; do
    out=$(mktemp)
    start=$(date +%s%N)
    "$app" >"$out" 2>/dev/null &
    pid=$!
    deadline=$((start + timeout_ns))
    while [ "$(date +%s%N)" -lt "$deadline" ]; do
        if grep -q '^first-frame ' "$out" 2>/dev/null; then
            break
        fi
        kill -0 "$pid" 2>/dev/null || break
    done
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
    frame=$(sed -n 's/^first-frame //p' "$out" 2>/dev/null | head -1)
    rm -f "$out"
    if [ -z "$frame" ]; then
        echo "no-frame" >&2
        exit 1
    fi
    echo $(( frame - start / 1000000 ))
    i=$((i + 1))
done
