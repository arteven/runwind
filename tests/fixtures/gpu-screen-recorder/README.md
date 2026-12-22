# gpu-screen-recorder stand-in

`stub.py` is launched in place of the real binary by the Recorder's contract tests (Linux). It takes the real arguments and
speaks the real `-ipc` socket protocol (a JSON object a line, each answered with `{"id", "result", "data"}`); what it prints and
when comes from the scenario a test writes beside it. The `.txt` files are the output transcripts the scenarios use.

They follow what the capture-engine research recorded (`update fps` lines once frames flow, `retrying without restore_token` when the
saved permission is refused, the first-frame time file with the monotonic and then the system clock in microseconds). They were not
captured by a program: `mise run test:desktop` with `RUNWIND_REFRESH_TRANSCRIPTS=1` rewrites them from the real tool on the owner's
machine, and the tests that use them go on passing when it does.
