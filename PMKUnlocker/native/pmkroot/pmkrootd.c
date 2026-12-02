/* pmkrootd - session daemon for the PMK userland root helper.
 *
 * Listens on the abstract unix socket "pmk_rootd", runs one command per
 * connection through /system/bin/sh with LD_PRELOAD pointing at
 * libpmkroot.so, and returns the exit code plus captured output.
 * The daemon runs with the caller's own privileges (uid 2000 on a normal
 * adb shell); it grants nothing the shell could not already do. */
#define _GNU_SOURCE 1
#include <errno.h>
#include <fcntl.h>
#include <poll.h>
#include <signal.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <sys/types.h>
#include <sys/un.h>
#include <sys/wait.h>
#include <time.h>
#include <unistd.h>

#include "pmkroot.h"

static int read_full(int fd, void *buf, size_t len) {
    unsigned char *p = (unsigned char *)buf;
    size_t got = 0;
    while (got < len) {
        ssize_t n = read(fd, p + got, len - got);
        if (n > 0) {
            got += (size_t)n;
            continue;
        }
        if (n < 0 && errno == EINTR) {
            continue;
        }
        return -1;
    }
    return 0;
}

static int write_full(int fd, const void *buf, size_t len) {
    const unsigned char *p = (const unsigned char *)buf;
    size_t sent = 0;
    while (sent < len) {
        ssize_t n = write(fd, p + sent, len - sent);
        if (n > 0) {
            sent += (size_t)n;
            continue;
        }
        if (n < 0 && errno == EINTR) {
            continue;
        }
        return -1;
    }
    return 0;
}

static int send_frame(int fd, int32_t code, const char *out, uint32_t len) {
    unsigned char head[8];
    uint32_t ucode = (uint32_t)code;

    memcpy(head, &ucode, 4);
    memcpy(head + 4, &len, 4);
    if (write_full(fd, head, sizeof(head)) != 0) {
        return -1;
    }
    if (len > 0 && write_full(fd, out, len) != 0) {
        return -1;
    }
    return 0;
}

static int timeout_secs(void) {
    const char *v = getenv("PMK_TIMEOUT");
    long n;

    if (v == NULL || v[0] == '\0') {
        return 300;
    }
    n = strtol(v, NULL, 10);
    if (n < 5 || n > 3600) {
        return 300;
    }
    return (int)n;
}

static void run_command(int conn, const char *cmd) {
    int pfd[2];
    pid_t pid;
    char *buf;
    size_t used = 0;
    size_t dropped = 0;
    int code = 127;
    int status = 0;
    struct timespec start;
    int limit = timeout_secs();
    int running = 1;

    buf = (char *)malloc(PMK_MAX_OUT);
    if (buf == NULL) {
        (void)send_frame(conn, 127, NULL, 0);
        return;
    }
    if (pipe(pfd) != 0) {
        free(buf);
        (void)send_frame(conn, 127, NULL, 0);
        return;
    }
    (void)clock_gettime(CLOCK_MONOTONIC, &start);
    pid = fork();
    if (pid < 0) {
        close(pfd[0]);
        close(pfd[1]);
        free(buf);
        (void)send_frame(conn, 127, NULL, 0);
        return;
    }
    if (pid == 0) {
        (void)setpgid(0, 0);
        close(pfd[0]);
        if (dup2(pfd[1], STDOUT_FILENO) < 0 || dup2(pfd[1], STDERR_FILENO) < 0) {
            _exit(127);
        }
        close(pfd[1]);
        (void)setenv("LD_PRELOAD", PMK_PRELOAD, 1);
        (void)setenv("PMK_ROOT", "1", 1);
        execl("/system/bin/sh", "sh", "-c", cmd, (char *)NULL);
        _exit(127);
    }
    close(pfd[1]);

    while (running) {
        struct pollfd p;
        struct timespec now;
        long elapsed;
        int pr;

        p.fd = pfd[0];
        p.events = POLLIN;
        p.revents = 0;
        pr = poll(&p, 1, 500);
        if (pr > 0 && (p.revents & (POLLIN | POLLHUP)) != 0) {
            ssize_t n = read(pfd[0], buf + used, PMK_MAX_OUT - used);
            if (n > 0) {
                used += (size_t)n;
                if (used == PMK_MAX_OUT) {
                    unsigned char sink[4096];
                    ssize_t m = read(pfd[0], sink, sizeof(sink));
                    if (m > 0) {
                        dropped += (size_t)m;
                        continue;
                    }
                    running = 0;
                }
                continue;
            }
            if (n == 0) {
                running = 0;
                continue;
            }
            if (errno == EINTR) {
                continue;
            }
            running = 0;
            continue;
        }
        if (pr < 0 && errno != EINTR) {
            running = 0;
            continue;
        }
        (void)clock_gettime(CLOCK_MONOTONIC, &now);
        elapsed = (long)(now.tv_sec - start.tv_sec);
        if (elapsed > limit) {
            (void)kill(-pid, SIGKILL);
            (void)kill(pid, SIGKILL);
            code = 124;
            running = 0;
        }
    }
    close(pfd[0]);

    if (waitpid(pid, &status, 0) == pid) {
        if (WIFEXITED(status)) {
            code = WEXITSTATUS(status);
        } else if (WIFSIGNALED(status) && code != 124) {
            code = 128 + WTERMSIG(status);
        }
    }
    if (dropped > 0) {
        const char *note = "\n[pmkroot: output truncated]\n";
        size_t nlen = strlen(note);
        if (used + nlen < PMK_MAX_OUT) {
            memcpy(buf + used, note, nlen);
            used += nlen;
        }
    }
    (void)send_frame(conn, code, buf, (uint32_t)used);
    free(buf);
}

static void handle(int conn) {
    uint32_t magic = 0;
    uint32_t len = 0;
    char *cmd;

    if (read_full(conn, &magic, sizeof(magic)) != 0 || read_full(conn, &len, sizeof(len)) != 0) {
        return;
    }
    if (magic != PMK_MAGIC || len == 0 || len > PMK_MAX_CMD) {
        (void)send_frame(conn, 126, NULL, 0);
        return;
    }
    cmd = (char *)malloc((size_t)len + 1u);
    if (cmd == NULL) {
        (void)send_frame(conn, 127, NULL, 0);
        return;
    }
    if (read_full(conn, cmd, len) != 0) {
        free(cmd);
        return;
    }
    cmd[len] = '\0';
    run_command(conn, cmd);
    free(cmd);
}

static int listen_socket(void) {
    struct sockaddr_un addr;
    socklen_t alen;
    int fd;
    size_t nlen = strlen(PMK_SOCK_NAME);

    fd = socket(AF_UNIX, SOCK_STREAM | SOCK_CLOEXEC, 0);
    if (fd < 0) {
        return -1;
    }
    memset(&addr, 0, sizeof(addr));
    addr.sun_family = AF_UNIX;
    memcpy(addr.sun_path + 1, PMK_SOCK_NAME, nlen);
    alen = (socklen_t)(offsetof(struct sockaddr_un, sun_path) + 1u + nlen);
    if (bind(fd, (struct sockaddr *)&addr, alen) != 0) {
        close(fd);
        return -1;
    }
    if (listen(fd, 8) != 0) {
        close(fd);
        return -1;
    }
    return fd;
}

int main(void) {
    int srv;
    struct sigaction sa;

    memset(&sa, 0, sizeof(sa));
    sa.sa_handler = SIG_IGN;
    (void)sigaction(SIGPIPE, &sa, NULL);

    srv = listen_socket();
    if (srv < 0) {
        fprintf(stderr, "pmkrootd: cannot listen on @%s: %s\n", PMK_SOCK_NAME, strerror(errno));
        return 1;
    }
    for (;;) {
        int conn = accept4(srv, NULL, NULL, SOCK_CLOEXEC);
        if (conn < 0) {
            if (errno == EINTR) {
                continue;
            }
            break;
        }
        handle(conn);
        close(conn);
    }
    close(srv);
    return 0;
}