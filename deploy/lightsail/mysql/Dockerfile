# MySQL with low-memory.cnf baked in, rather than bind-mounted.
#
# MySQL ignores an option file that anyone can write to - silently, but for one
# warning in its own log. A bind mount from a Windows checkout always shows as
# 0777 inside the container, so the local cloud simulation ran on stock settings
# (Performance Schema on, a 128 MB pool, 151 connections) while claiming to
# mirror production, and a deploy copied over from Windows would have done the
# same on the server. Copied in with fixed permissions, the file applies
# wherever the image is built.
#
# 8.4, the LTS line: 8.0 reached its end of life in April 2026 and gets no more
# security fixes. The tag follows 8.4's patch releases. 8.4 upgrades an 8.0 data
# directory in place on its first start, and that volume cannot go back to 8.0
# afterwards - take a dump first (bin/backup).
#
# Every release rebuilds this (bin/release). An unchanged directory reuses the
# cached image, so the database container is only recreated when this file or
# the .cnf actually changes.
FROM mysql:8.4

COPY --chmod=0644 low-memory.cnf /etc/mysql/conf.d/low-memory.cnf
