/* pmksu - client for the PMK userland root session.
 *
 *   pmksu -c "id"        run one command in the session
 *   pmksu --check        ask the session what uid it reports
 *   pmksu --version      print the client version
 *
 * Exit status is the command's own exit status (or 124 on timeout). */
#define _GNU_SOURCE 1
#include <errno.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <sys/un.h>
#include <unistd.h>

#include "pmkroot.h"

#define PMK_CLIENT_VERSION "1.0"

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

static int connect_session(void) {
    struct sockaddr_un addr;
    socklen_t alen;
    size_t nlen = strlen(PMK_SOCK_NAME);
    int fd = socket(AF_UNIX, SOCK_STREAM | SOCK_CLOEXEC, 0);

    if (fd < 0) {
        return -1;
    }
    memset(&addr, 0, sizeof(addr));
    addr.sun_family = AF_UNIX;
    memcpy(addr.sun_path + 1, PMK_SOCK_NAME, nlen);
    alen = (socklen_t)(offsetof(struct sockaddr_un, sun_path) + 1u + nlen);
    if (connect(fd, (struct sockaddr *)&addr, alen) != 0) {
        close(fd);
        return -1;
    }
    return fd;
}

static int send_request(int fd, const char *cmd, uint32_t len) {
    unsigned char head[8];

    memcpy(head, &(uint32_t){PMK_MAGIC}, 4);
    memcpy(head + 4, &len, 4);
    if (write(fd, head, sizeof(head)) != (ssize_t)sizeof(head)) {
        return -1;
    }
    if (write(fd, cmd, len) != (ssize_t)len) {
        return -1;
    }
    return 0;
}

int main(int argc, char **argv) {
    const char *cmd = NULL;
    char *joined = NULL;
    int fd;
    uint32_t code = 0;
    uint32_t len = 0;

    if (argc >= 2 && strcmp(argv[1], "--version") == 0) {
        puts("pmksu " PMK_CLIENT_VERSION);
        return 0;
    }
    if (argc >= 3 && strcmp(argv[1], "-c") == 0) {
        cmd = argv[2];
    } else if (argc >= 2 && strcmp(argv[1], "--check") == 0) {
        cmd = "id; getenforce; getprop ro.debuggable";
    } else if (argc >= 2) {
        size_t total = 0;
        int i;
        for (i = 1; i < argc; i++) {
            total += strlen(argv[i]) + 1u;
        }
        joined = (char *)calloc(total + 1u, 1u);
        if (joined == NULL) {
            return 127;
        }
        for (i = 1; i < argc; i++) {
            if (i > 1) {
                strcat(joined, " ");
            }
            strcat(joined, argv[i]);
        }
        cmd = joined;
    } else {
        fprintf(stderr, "usage: pmksu -c \"command\" | --check | --version\n");
        return 2;
    }
    if (strlen(cmd) == 0 || strlen(cmd) > PMK_MAX_CMD) {
        free(joined);
        return 2;
    }
    fd = connect_session();
    if (fd < 0) {
        fprintf(stderr, "pmksu: session is not running (start pmkrootd first)\n");
        free(joined);
        return 111;
    }
    if (send_request(fd, cmd, (uint32_t)strlen(cmd)) != 0) {
        close(fd);
        free(joined);
        return 111;
    }
    if (read_full(fd, &code, 4) != 0 || read_full(fd, &len, 4) != 0) {
        close(fd);
        free(joined);
        return 111;
    }
    if (len > PMK_MAX_OUT) {
        close(fd);
        free(joined);
        return 111;
    }
    if (len > 0) {
        char *out = (char *)malloc(len);
        if (out != NULL) {
            if (read_full(fd, out, len) == 0) {
                (void)!write(STDOUT_FILENO, out, len);
            }
            free(out);
        }
    }
    close(fd);
    free(joined);
    return (int)(code > 255u ? 255u : code);
}