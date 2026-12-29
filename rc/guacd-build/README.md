# guacd for Windows (Cygwin, in-process patch)

Apache ships no native Windows `guacd`. Cygwin can build it, but guacd's normal
design forks a child process per connection and passes the client socket over a
UNIX socket with `SCM_RIGHTS`. Cygwin does not implement `SCM_RIGHTS` (verified
with a minimal sendmsg/recvmsg test: the ancillary data is dropped), so an
unpatched Cygwin guacd accepts `select` and then hangs forever waiting for the
user socket.

`cygwin-inprocess.patch` changes guacd so that, on Cygwin, the protocol plugin
is loaded in the daemon process and each user socket is handed directly to the
existing per-user thread instead of being sent through a socket pair. One
process can host multiple clients; the client is freed when its last user
leaves. This patch is local to `src/guacd/{proc.c,proc.h,connection.c}` and does
not touch libguac or the RDP plugin.

## Installed layout

| Path | Contents |
|---|---|
| `C:\cygwin64\usr\local\sbin\guacd.exe` | daemon |
| `C:\cygwin64\usr\local\lib\cygguac-client-rdp.dll` | RDP plugin (loaded via `PATH`) |
| `C:\cygwin64\usr\local\lib\cygguac-24.dll` | libguac |
| `C:\cygwin64\usr\lib\freerdp2\cygguacai-client.dll` | RDPEI plugin |
| `C:\cygwin64\usr\lib\freerdp2\cygguac-common-svc-client.dll` | common service plugin |

`rc\config.json` starts it with:

```
C:\cygwin64\bin\bash.exe -lc "export PATH=/usr/local/sbin:/usr/local/bin:/usr/local/lib:/usr/lib/freerdp2:/usr/bin:/bin; exec /usr/local/sbin/guacd -f -b 127.0.0.1 -l 4822"
```

`/usr/local/lib` must be on `PATH` because `guac_client_load_plugin()` calls
`dlopen("cygguac-client-rdp.dll")`.

## Rebuild

Prerequisites: Cygwin 64-bit at `C:\cygwin64` with
`gcc-core gcc-g++ make autoconf automake libtool pkg-config patch perl gawk
sed grep diffutils findutils which` plus `libfreerdp2-devel libwinpr2-devel
libcairo-devel libjpeg-devel libpng-devel libuuid-devel libssl-devel
libglib2.0-devel`.

```
tar xzf guacamole-server-1.5.5.tar.gz
cd guacamole-server-1.5.5
patch -p1 < /cygdrive/c/ADMIN/rc/guacd-build/cygwin-inprocess.patch
autoreconf -fi
CPPFLAGS=-D_GNU_SOURCE ./configure --prefix=/usr/local \
  --with-winsock=no --disable-guacenc --disable-guaclog \
  --disable-ssh --disable-telnet --disable-vnc --disable-kubernetes \
  --without-pulse --without-libvorbis --without-libwebp --without-ffmpeg
make -j4 && make install
```

Source: <https://github.com/apache/guacamole-server/archive/refs/tags/1.5.5.tar.gz>
(the yacp 1.5.5 Cygwin port's `configure.ac` Werror patches are not required).

## Checks

```
/usr/local/sbin/guacd -v
# -> Guacamole proxy daemon (guacd) version 1.5.5

bash -lc 'export PATH=/usr/local/sbin:/usr/local/bin:/usr/local/lib:/usr/lib/freerdp2:/usr/bin:/bin; /usr/local/sbin/guacd -f -L debug -b 127.0.0.1 -l 4822'
# then run the relay and open the Remote tab; logs\guacd.log shows the RDP
# connection, NLA result and disconnect.
```

FreeRDP on Cygwin is 2.0.0-rc2; NLA with a non-blank password works. Blank
passwords are rejected by the RDP server, which is why the account has a
password (see the main README).
