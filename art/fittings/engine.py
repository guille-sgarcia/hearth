"""Propagate Godot failures even when the process itself returns success."""
import re
import subprocess
import sys

# No exceptions currently. Every future exception needs a narrow pattern and
# a reason here. Resource leak warnings are not engine errors.
ALLOWED = {}
ERROR = re.compile(r'(^|\s)(?:SCRIPT )?ERROR:')


def check_log(text):
    errors = [line for line in text.splitlines() if ERROR.search(line)
              and not any(re.fullmatch(pattern, line) for pattern in ALLOWED)]
    if errors:
        raise RuntimeError(f'{len(errors)} engine errors, first was {errors[0]}')


def run(cmd, **kwargs):
    result = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                            text=True, errors='replace', **kwargs)
    print(result.stdout, end='')
    check_log(result.stdout)
    result.check_returncode()


if __name__ == '__main__':
    run(sys.argv[1:])
