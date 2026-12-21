#!/usr/bin/env python3
"""Compatibility entry point for notes now maintained by Alvis Memory."""

import sys
from opus_components import ComponentError, activate_memory, load_memory_module

if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass
    try:
        args = sys.argv[1:]
        if args[:1] == ["install"]:
            # Import through the desktop compatibility module before Alvis Memory is activated.
            from coding_setup import main
            raise SystemExit(main(args[1:]))
        activate_memory(("brain",))
        from brain import BrainError, main
        if args[:1] == ["record"]:
            from argparse import ArgumentParser
            legacy = ArgumentParser(add_help=False, allow_abbrev=False)
            legacy.add_argument("--orchestration")
            legacy.add_argument("--no-report", action="store_true")
            options, args = legacy.parse_known_args(args)
            if options.orchestration and not options.no_report:
                from coding_setup import orchestration_report
                try:
                    report = orchestration_report(options.orchestration)
                except BrainError as error:
                    print(str(error), file=sys.stderr)
                    raise SystemExit(2)
                if "--summary" in args:
                    index = args.index("--summary") + 1
                    args[index] += "\n\n## Relatório da orquestração\n\n" + report
                else:
                    args += ["--summary", "## Relatório da orquestração\n\n" + report]
        raise SystemExit(main(args))
    except (ComponentError, OSError) as error:
        print(str(error), file=sys.stderr)
        raise SystemExit(2)
else:
    load_memory_module("brain")
