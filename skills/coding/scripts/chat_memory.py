#!/usr/bin/env python3
"""Compatibility entry point for existing Coding Opus memory commands and hooks."""

import runpy
import sys
from opus_components import ComponentError, activate_memory, load_memory_module

if __name__ == "__main__":
    try:
        entry = activate_memory() / "chat_memory.py"
    except ComponentError as error:
        if "hook" in sys.argv[1:]:
            print("{}")
            raise SystemExit(0)
        print(str(error), file=sys.stderr)
        raise SystemExit(1)
    runpy.run_path(str(entry), run_name="__main__")
else:
    load_memory_module("chat_memory")
