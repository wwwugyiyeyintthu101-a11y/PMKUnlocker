/* libpmkroot.so - PMK userland root session (LD_PRELOAD interposer).
 *
 * Activated only when PMK_ROOT=1 is in the environment, so the library is
 * inert everywhere else. It interposes identity/SELinux lookups and
 * propagates itself to child processes. It never writes to disk and never
 * changes kernel state. */
#define _GNU_SOURCE 1
#include <dlfcn.h>
#include <errno.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include <sys/system_properties.h>
#include <sys/types.h>
#include <unistd.h>

#include "pmkroot.h"

#define PMK_EXPORT __attribute__((visibility("default")))

static int g_active = -1;

static int pmk_on(void) {
    if (g_active < 0) {
        const char *v = getenv("PMK_ROOT");
        g_active = (v != NULL && v[0] == '1') ? 1 : 0;
    }
    return g_active;
}

static void *pmk_sym(const char *name) {
    return dlsym(RTLD_NEXT, name);
}

/* True for paths the session itself owns; a fake-root shell may always reach
 * these even though the real caller is uid 2000. */
static int pmk_path_allowed(const char *path) {
    const char *extra;
    const char *p;
    size_t n = sizeof(PMK_DIR) - 1u;

    if (path == NULL) {
        return 0;
    }
    if (strncmp(path, PMK_DIR, n) == 0 && (path[n] == '\0' || path[n] == '/')) {
        return 1;
    }
    extra = getenv("PMK_ALLOW_PATHS");
    if (extra == NULL || extra[0] == '\0') {
        return 0;
    }
    p = extra;
    while (*p != '\0') {
        const char *end = strchr(p, ';');
        size_t len = (end != NULL) ? (size_t)(end - p) : strlen(p);
        if (len > 0u && strncmp(path, p, len) == 0) {
            return 1;
        }
        if (end == NULL) {
            break;
        }
        p = end + 1;
    }
    return 0;
}

#define PMK_ID_GETTER(fn, type)                                              \
    PMK_EXPORT type fn(void) {                                               \
        static type (*real)(void);                                           \
        if (pmk_on()) {                                                      \
            return (type)0;                                                  \
        }                                                                    \
        if (real == NULL) {                                                  \
            real = (type (*)(void))pmk_sym(#fn);                             \
        }                                                                    \
        return (real != NULL) ? real() : (type)-1;                           \
    }

PMK_ID_GETTER(getuid, uid_t)
PMK_ID_GETTER(geteuid, uid_t)
PMK_ID_GETTER(getgid, gid_t)
PMK_ID_GETTER(getegid, gid_t)

#define PMK_ID_SETTER(fn, type)                                              \
    PMK_EXPORT int fn(type id) {                                             \
        static int (*real)(type);                                            \
        if (pmk_on()) {                                                      \
            (void)id;                                                        \
            return 0;                                                        \
        }                                                                    \
        if (real == NULL) {                                                  \
            real = (int (*)(type))pmk_sym(#fn);                              \
        }                                                                    \
        return (real != NULL) ? real(id) : -1;                               \
    }

PMK_ID_SETTER(setuid, uid_t)
PMK_ID_SETTER(seteuid, uid_t)
PMK_ID_SETTER(setgid, gid_t)
PMK_ID_SETTER(setegid, gid_t)

PMK_EXPORT int setresuid(uid_t r, uid_t e, uid_t s) {
    static int (*real)(uid_t, uid_t, uid_t);
    if (pmk_on()) {
        (void)r; (void)e; (void)s;
        return 0;
    }
    if (real == NULL) {
        real = (int (*)(uid_t, uid_t, uid_t))pmk_sym("setresuid");
    }
    return (real != NULL) ? real(r, e, s) : -1;
}

PMK_EXPORT int setresgid(gid_t r, gid_t e, gid_t s) {
    static int (*real)(gid_t, gid_t, gid_t);
    if (pmk_on()) {
        (void)r; (void)e; (void)s;
        return 0;
    }
    if (real == NULL) {
        real = (int (*)(gid_t, gid_t, gid_t))pmk_sym("setresgid");
    }
    return (real != NULL) ? real(r, e, s) : -1;
}

PMK_EXPORT int access(const char *path, int mode) {
    static int (*real)(const char *, int);
    int rc;

    if (real == NULL) {
        real = (int (*)(const char *, int))pmk_sym("access");
    }
    if (real == NULL) {
        errno = ENOSYS;
        return -1;
    }
    rc = real(path, mode);
    if (rc == 0) {
        return 0;
    }
    if (pmk_on() && pmk_path_allowed(path)) {
        return 0;
    }
    return rc;
}

PMK_EXPORT int faccessat(int dirfd, const char *path, int mode, int flags) {
    static int (*real)(int, const char *, int, int);
    int rc;

    if (real == NULL) {
        real = (int (*)(int, const char *, int, int))pmk_sym("faccessat");
    }
    if (real == NULL) {
        errno = ENOSYS;
        return -1;
    }
    rc = real(dirfd, path, mode, flags);
    if (rc == 0) {
        return 0;
    }
    if (pmk_on() && pmk_path_allowed(path)) {
        return 0;
    }
    return rc;
}

PMK_EXPORT int __system_property_get(const char *name, char *value) {
    static int (*real)(const char *, char *);

    if (pmk_on() && name != NULL) {
        if (strcmp(name, "ro.debuggable") == 0) {
            if (value != NULL) {
                memcpy(value, "1", 2);
            }
            return 1;
        }
        if (strcmp(name, "ro.secure") == 0) {
            if (value != NULL) {
                memcpy(value, "0", 2);
            }
            return 1;
        }
    }
    if (real == NULL) {
        real = (int (*)(const char *, char *))pmk_sym("__system_property_get");
    }
    return (real != NULL) ? real(name, value) : 0;
}

/* Android's getprop reads a property through a callback, not through
 * __system_property_get, so the callback and the legacy reader need the same
 * answer. The real value is captured first; only the two properties this
 * session claims are substituted. */
static const char *pmk_prop_override(const char *name) {
    if (name == NULL) {
        return NULL;
    }
    if (strcmp(name, "ro.debuggable") == 0) {
        return "1";
    }
    if (strcmp(name, "ro.secure") == 0) {
        return "0";
    }
    return NULL;
}

struct pmk_prop_copy {
    char name[PROP_NAME_MAX];
    char value[PROP_VALUE_MAX];
    uint32_t serial;
    int has;
};

static void pmk_prop_capture(void *cookie, const char *name, const char *value, uint32_t serial) {
    struct pmk_prop_copy *copy = (struct pmk_prop_copy *)cookie;
    if (copy == NULL) {
        return;
    }
    snprintf(copy->name, sizeof(copy->name), "%s", name != NULL ? name : "");
    snprintf(copy->value, sizeof(copy->value), "%s", value != NULL ? value : "");
    copy->serial = serial;
    copy->has = 1;
}

typedef void (*pmk_prop_cb)(void *, const char *, const char *, uint32_t);

PMK_EXPORT void __system_property_read_callback(const prop_info *pi, pmk_prop_cb cb, void *cookie) {
    static void (*real)(const void *, pmk_prop_cb, void *);
    struct pmk_prop_copy copy;
    const char *fixed;

    if (real == NULL) {
        real = (void (*)(const void *, pmk_prop_cb, void *))pmk_sym("__system_property_read_callback");
    }
    if (real == NULL || cb == NULL) {
        return;
    }
    memset(&copy, 0, sizeof(copy));
    real(pi, pmk_prop_capture, &copy);
    if (!copy.has) {
        return;
    }
    fixed = pmk_on() ? pmk_prop_override(copy.name) : NULL;
    cb(cookie, copy.name, fixed != NULL ? fixed : copy.value, copy.serial);
}

PMK_EXPORT int __system_property_read(const prop_info *pi, char *name, char *value) {
    static int (*real)(const void *, char *, char *);
    char captured_name[PROP_NAME_MAX];
    char captured_value[PROP_VALUE_MAX];
    const char *fixed;
    int len;

    if (real == NULL) {
        real = (int (*)(const void *, char *, char *))pmk_sym("__system_property_read");
    }
    if (real == NULL) {
        return 0;
    }
    len = real(pi, captured_name, captured_value);
    if (len <= 0) {
        return len;
    }
    fixed = pmk_on() ? pmk_prop_override(captured_name) : NULL;
    if (name != NULL) {
        snprintf(name, PROP_NAME_MAX, "%s", captured_name);
    }
    if (value != NULL) {
        snprintf(value, PROP_VALUE_MAX, "%s", fixed != NULL ? fixed : captured_value);
    }
    return fixed != NULL ? (int)strlen(fixed) : len;
}

#define PMK_SELINUX_GETTER(fn)                                               \
    PMK_EXPORT int fn(void) {                                                \
        static int (*real)(void);                                            \
        if (pmk_on()) {                                                      \
            return 0;                                                        \
        }                                                                    \
        if (real == NULL) {                                                  \
            real = (int (*)(void))pmk_sym(#fn);                              \
        }                                                                    \
        if (real == NULL) {                                                  \
            errno = ENOSYS;                                                  \
            return -1;                                                       \
        }                                                                    \
        return real();                                                       \
    }

PMK_SELINUX_GETTER(getenforce)
PMK_SELINUX_GETTER(security_getenforce)

/* Enabled/Disabled is a different question from Enforcing/Permissive: the
 * session lies that SELinux is enabled and permissive, so a caller that checks
 * is_selinux_enabled() first still reaches the permissive branch. */
PMK_EXPORT int is_selinux_enabled(void) {
    static int (*real)(void);
    if (pmk_on()) {
        return 1;
    }
    if (real == NULL) {
        real = (int (*)(void))pmk_sym("is_selinux_enabled");
    }
    if (real == NULL) {
        errno = ENOSYS;
        return -1;
    }
    return real();
}

/* Rebuild the environment with this library injected, so a shell that spawns
 * another tool keeps the session. */
static char **pmk_env_build(char *const envp[]) {
    size_t n = 0;
    size_t i;
    size_t k = 0;
    char **out;

    while (envp != NULL && envp[n] != NULL) {
        n++;
    }
    out = (char **)calloc(n + 3u, sizeof(char *));
    if (out == NULL) {
        return NULL;
    }
    for (i = 0; i < n; i++) {
        const char *e = envp[i];
        if (strncmp(e, "LD_PRELOAD=", 11u) == 0 || strncmp(e, "PMK_ROOT=", 9u) == 0) {
            continue;
        }
        out[k++] = envp[i];
    }
    out[k++] = "LD_PRELOAD=" PMK_PRELOAD;
    out[k++] = "PMK_ROOT=1";
    out[k] = NULL;
    return out;
}

PMK_EXPORT int execve(const char *path, char *const argv[], char *const envp[]) {
    static int (*real)(const char *, char *const[], char *const[]);
    char **env;
    int rc;
    int saved;

    if (real == NULL) {
        real = (int (*)(const char *, char *const[], char *const[]))pmk_sym("execve");
    }
    if (real == NULL) {
        errno = ENOSYS;
        return -1;
    }
    if (!pmk_on()) {
        return real(path, argv, envp);
    }
    env = pmk_env_build(envp);
    if (env == NULL) {
        return real(path, argv, envp);
    }
    rc = real(path, argv, env);
    saved = errno;
    free(env);
    errno = saved;
    return rc;
}

__attribute__((constructor)) static void pmk_init(void) {
    const char *dbg = getenv("PMK_DEBUG");
    (void)pmk_on();
    if (dbg != NULL && dbg[0] == '1') {
        const char *tag = pmk_on() ? "active" : "inert";
        (void)!write(STDERR_FILENO, "pmkroot: ", 9);
        (void)!write(STDERR_FILENO, tag, strlen(tag));
        (void)!write(STDERR_FILENO, "\n", 1);
    }
}