/* pmkroot.h - shared protocol constants for the PMK userland root session.
 * Independent implementation; no third-party code is included. */
#ifndef PMKROOT_H
#define PMKROOT_H

/* Abstract unix socket name (no on-disk socket file, no permission gap). */
#define PMK_SOCK_NAME "pmk_rootd"

/* Request magic: 'P' 'M' 'K' '1' (little endian on device). */
#define PMK_MAGIC 0x314b4d50u

#define PMK_DIR      "/data/local/tmp/pmkroot"
#define PMK_PRELOAD  PMK_DIR "/libpmkroot.so"
#define PMK_DAEMON   PMK_DIR "/pmkrootd"
#define PMK_CLIENT   PMK_DIR "/pmksu"

#define PMK_MAX_CMD  (64u * 1024u)
#define PMK_MAX_OUT  (1024u * 1024u)

#endif /* PMKROOT_H */