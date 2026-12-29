Here's the cleanest way to set the Ubuntu box up so agents (running from your Windows machine over SSH) can control it safely — matched to what the `aspire deploy` skill actually does on the server.


## 1. Dedicated deploy user + dedicated key


Don't give agents root or your personal login. On Ubuntu:


```bash
sudo useradd --create-home --shell /bin/bash objectservice-deploy
sudo passwd -l objectservice-deploy

# Generate a key just for this on Windows:
#   ssh-keygen -t ed25519 -f $env:USERPROFILE\.ssh\objectservice_deploy -C objectservice-deploy
sudo install -d -m 700 -o objectservice-deploy -g objectservice-deploy /home/objectservice-deploy/.ssh
```


Put the public key in `/home/objectservice-deploy/.ssh/authorized_keys` (mode 600) with a LAN-only source restriction:


```
from="192.168.0.0/16",restrict ssh-ed25519 AAAA... objectservice-deploy
```


`restrict` disables forwarding/ptys (the skill runs non-interactive commands only).


## 2. Harden sshd


Create `/etc/ssh/sshd_config.d/60-objectservice.conf`:


```
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin no
PubkeyAuthentication yes
AllowUsers objectservice-deploy <your-admin-user>
```


Then `sudo sshd -t && sudo systemctl reload ssh`. Keep port 22 firewalled to the LAN (`sudo ufw allow from 192.168.1.0/24 to any port 22 proto tcp`); if you need access from outside, use Tailscale/Cloudflare Tunnel rather than exposing SSH to the internet.


## 3. Scope the sudo rights to exactly what the skill needs


With `UseSudo: true`, the skill runs `sudo -n` for docker, the legacy systemd unit, and compose-file installs. Create `/etc/sudoers.d/objectservice-deploy` (mode 0440, via `sudo visudo -f`) — replace `objectservice.service` with your real legacy unit name:


```sudoers
Defaults:objectservice-deploy !requiretty
Cmnd_Alias OBJECTSERVICE_DEPLOY = \
    /usr/bin/true, \
    /usr/bin/docker, \
    /usr/bin/mkdir -p /opt/objectservice, \
    /usr/bin/install -m 600 -o objectservice-deploy -g objectservice-deploy -D * /opt/objectservice/*, \
    /usr/bin/cp -p /opt/objectservice/* /opt/objectservice/*, \
    /usr/bin/rm -f /opt/objectservice/*, \
    /usr/bin/test *, \
    /usr/bin/stat -Lc *, \
    /usr/bin/df -Pm *, \
    /usr/bin/grep -Eq *, \
    /usr/bin/systemctl show -p LoadState --value objectservice.service, \
    /usr/bin/systemctl is-active objectservice.service, \
    /usr/bin/systemctl is-enabled objectservice.service, \
    /usr/bin/systemctl start objectservice.service, \
    /usr/bin/systemctl stop objectservice.service, \
    /usr/bin/systemctl disable objectservice.service
objectservice-deploy ALL=(root) NOPASSWD: OBJECTSERVICE_DEPLOY
```


Be aware of the honest caveat: **docker access is root-equivalent** (a container can mount `/`), so the real security boundary is the dedicated key + `from=` LAN restriction + audit logging in `journalctl`/auth logs — not the sudoers list. If you'd rather avoid passwordless sudo entirely, the alternative is adding the deploy user to the `docker` group, making `/opt/objectservice` owned by the deploy user, doing the one-time legacy systemd cutover manually, and running the skill with `UseSudo: false` and `LegacySystemdUnit: ""`.


Also set ownership expectations once:


```bash
sudo install -d -o objectservice-deploy -g objectservice-deploy -m 750 /opt/objectservice
sudo chown -R 1654:1654 /opt/objectservice/data   # container UID:GID that writes loco.db
```


## 4. Client-side SSH alias


`~/.ssh/config` on Windows:


```
Host objectservice
    HostName 192.168.1.155
    User objectservice-deploy
    IdentityFile ~/.ssh/objectservice_deploy
    IdentitiesOnly yes
```


## 5. Verify, then let the skill discover the rest


```bash
ssh objectservice "sudo -n docker info >/dev/null && sudo -n systemctl is-active objectservice.service && echo OK"
```


Then run the skill's read-only `.github/skills/deploy-object-service/scripts/discover.ps1` — it collects Docker/Compose, the legacy unit, the `cloudflared` port/config, and paths, and you drop those values (plus `SshUser: "objectservice-deploy"` and `SshKeyPath`) into `.deploy/objectservice.deployment.json`.


For general agent control beyond deployment, keep the agent on your Windows machine driving this narrow SSH identity rather than installing an agent on the server; if you later want wider server automation, add a second admin key/user so the deploy identity stays minimal.