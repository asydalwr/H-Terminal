// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Pure POSIX PTY session helper for H-Terminal on Linux (x86_64 and ARM64).
// Invoked via .NET's native forkAndExecProcess so managed code never calls fork().

#define _GNU_SOURCE
#include <errno.h>
#include <fcntl.h>
#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/ioctl.h>
#include <termios.h>
#include <unistd.h>

static void reset_signals(void) {
    sigset_t empty;
    sigemptyset(&empty);
    sigprocmask(SIG_SETMASK, &empty, NULL);

    struct sigaction sa;
    sa.sa_handler = SIG_DFL;
    sigemptyset(&sa.sa_mask);
    sa.sa_flags = 0;

    for (int sig = 1; sig < NSIG; sig++) {
        if (sig == SIGKILL || sig == SIGSTOP)
            continue;
        (void)sigaction(sig, &sa, NULL);
    }
}

int main(int argc, char *argv[]) {
    // Expected: hterminal-pty-helper <pts_path> <cols> <rows> <exec_path> <argv0> [args...]
    if (argc < 6) {
        fprintf(stderr, "hterminal-pty-helper: invalid arguments\n");
        return 126;
    }

    const char *pts_path = argv[1];
    long cols = strtol(argv[2], NULL, 10);
    long rows = strtol(argv[3], NULL, 10);
    const char *exec_path = argv[4];
    char **child_argv = &argv[5];

    if (setsid() < 0) {
        perror("hterminal-pty-helper: setsid");
        return 126;
    }

    reset_signals();

    int slave_fd = open(pts_path, O_RDWR);
    if (slave_fd < 0) {
        perror("hterminal-pty-helper: open slave pts");
        return 126;
    }

    if (ioctl(slave_fd, TIOCSCTTY, 0) < 0) {
        perror("hterminal-pty-helper: TIOCSCTTY");
        close(slave_fd);
        return 126;
    }

    if (cols > 0 && rows > 0 && cols <= 32767 && rows <= 32767) {
        struct winsize ws = {0};
        ws.ws_col = (unsigned short)cols;
        ws.ws_row = (unsigned short)rows;
        (void)ioctl(slave_fd, TIOCSWINSZ, &ws);
    }

    struct termios tio;
    if (tcgetattr(slave_fd, &tio) == 0) {
        tio.c_iflag |= IUTF8;
        (void)tcsetattr(slave_fd, TCSANOW, &tio);
    }

    if (dup2(slave_fd, STDIN_FILENO) < 0 ||
        dup2(slave_fd, STDOUT_FILENO) < 0 ||
        dup2(slave_fd, STDERR_FILENO) < 0) {
        perror("hterminal-pty-helper: dup2");
        close(slave_fd);
        return 126;
    }

    if (slave_fd > STDERR_FILENO)
        close(slave_fd);

    // Close any stray inherited descriptors above stderr.
    long max_fd = sysconf(_SC_OPEN_MAX);
    if (max_fd < 0 || max_fd > 4096)
        max_fd = 1024;
    for (int fd = 3; fd < (int)max_fd; fd++)
        (void)close(fd);

    execv(exec_path, child_argv);
    fprintf(stderr, "hterminal-pty-helper: execv '%s' failed: %d\n", exec_path, errno);
    _exit(127);
}
