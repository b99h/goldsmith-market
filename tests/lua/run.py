"""Offline tests for the Goldsmith addon.

Loads the addon files in .toc order into LuaJIT (Lua 5.1, like the game)
with the stand-ins from harness.lua, then runs a test file.

    pip install lupa
    python3 tests/lua/run.py            # runs every test_*.lua here
    python3 tests/lua/run.py test_cooldowns.lua
"""
import glob
import os
import sys

from lupa import luajit21

HERE = os.path.dirname(os.path.abspath(__file__))
ADDON = os.path.join(HERE, "..", "..", "src", "Addon", "Goldsmith")


def run(test_file):
    lua = luajit21.LuaRuntime(unpack_returned_tuples=True)
    lua.execute(open(os.path.join(HERE, "harness.lua"), encoding="utf-8").read())
    load = lua.eval(
        "function(src, name) local f, e = loadstring(src, '@' .. name);"
        " if not f then error(e) end; return f end")
    ns = lua.table()
    toc = os.path.join(ADDON, "Goldsmith.toc")
    files = [l.strip() for l in open(toc, encoding="utf-8") if l.strip().endswith(".lua")]
    for f in files:
        load(open(os.path.join(ADDON, f), encoding="utf-8").read(), f)("Goldsmith", ns)
    load(open(os.path.join(HERE, "lib.lua"), encoding="utf-8").read(), "lib.lua")()
    load(open(test_file, encoding="utf-8").read(), os.path.basename(test_file))()
    passed, failed = lua.globals().RunTests(ns)
    return passed, failed


def main():
    names = sys.argv[1:] or sorted(os.path.basename(p) for p in glob.glob(os.path.join(HERE, "test_*.lua")))
    total_failed = 0
    for name in names:
        passed, failed = run(os.path.join(HERE, name))
        print(f"{name}: {passed} passed, {failed} failed")
        total_failed += failed
    sys.exit(1 if total_failed else 0)


if __name__ == "__main__":
    main()
