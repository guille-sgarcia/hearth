// Linux x86-64, diagnostic exports only. Sample our own main thread every
// millisecond of CPU time. Resolve library names after the measured interval.
#define _GNU_SOURCE
#include <dlfcn.h>
#include <signal.h>
#include <stdint.h>
#include <stdio.h>
#include <sys/syscall.h>
#include <time.h>
#include <ucontext.h>
#include <unistd.h>

static timer_t timer;
static volatile sig_atomic_t frame = -1, count;
static struct { int frame; uintptr_t pc; } points[300000];
static int signo;

static void tick(int sig, siginfo_t *info, void *ctx) {
    (void)sig; (void)info;
    int i = count;
    if (frame < 0 || i >= 300000) return;
    points[i].frame = frame;
    points[i].pc = ((ucontext_t *)ctx)->uc_mcontext.gregs[REG_RIP];
    count = i + 1;
}

int sample_begin(void) {
    struct sigaction prior = {0}, action = {.sa_sigaction=tick, .sa_flags=SA_SIGINFO|SA_RESTART};
    sigemptyset(&action.sa_mask);
    int signal_no = SIGRTMAX - 3;
    if (sigaction(signal_no, NULL, &prior) || prior.sa_handler != SIG_DFL) return -1;
    if (sigaction(signal_no, &action, NULL)) return -2;
    struct sigevent event = {.sigev_notify=SIGEV_THREAD_ID, .sigev_signo=signal_no};
    event._sigev_un._tid = syscall(SYS_gettid);
    if (timer_create(CLOCK_THREAD_CPUTIME_ID, &event, &timer)) return -3;
    struct itimerspec period = {.it_interval={0,1000000}, .it_value={0,1000000}};
    if (timer_settime(timer, 0, &period, NULL)) return -4;
    signo = signal_no;
    return 0;
}

void sample_frame(int n) { frame = n; }

void sample_end(const char *path) {
    if (!signo) return;
    timer_delete(timer);
    frame = -1;
    FILE *f = fopen(path, "w");
    if (!f) return;
    fprintf(f,"frame,module,symbol,offset\n");
    for (int i=0; i<count; i++) {
        Dl_info d = {0};
        dladdr((void *)points[i].pc, &d);
        fprintf(f,"%d,%s,%s,%lx\n",points[i].frame,d.dli_fname ? d.dli_fname : "jit",
            d.dli_sname ? d.dli_sname : "?",d.dli_fbase ? points[i].pc-(uintptr_t)d.dli_fbase : 0UL);
    }
    fclose(f);
}
