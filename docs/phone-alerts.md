# Phone Remote: HTTPS and alerts

Alerts reach your phone even when the app is closed ("HP is low", "Queue finished", ...). They need two things the plain page does not have: **HTTPS** and a phone that can receive push messages. Both come through **Tailscale**.

## One-time setup

1. **Tailscale** on the computer and the phone, signed in to the same account (see the Phone Remote section of the README).
2. **Turn on HTTPS certificates for your tailnet.** In the Tailscale admin console open *DNS*, scroll to *HTTPS Certificates* and press *Enable HTTPS*. (Without this the Phone window says: "HTTPS is off: Turn on HTTPS certificates…".) Tailscale then issues a real certificate for the computer's name, for example `my-pc.tailnet-1234.ts.net`. The certificate is kept in the mod's data folder and renewed by the mod before it expires.
   - **Linux:** `tailscale cert` needs permission: run `sudo tailscale set --operator=$USER` once.
3. In the game's **Phone** window pick the **Tailscale** address and press **Start**. After a moment the window says *HTTPS is on* and the address starts with `https://` and shows the computer's Tailscale name. Scan the new QR code (or *Copy address*).
4. **iPhone:** share → *Add to Home Screen* (keep **Open as Web App** on) and open the app from its icon, then pair by typing the code. iPhone only allows alerts for home-screen apps (iOS 16.4 or newer). **Android:** Chrome's menu → *Install app* works too, but alerts also work in a normal tab.
5. In the app: **More → Alerts → Turn on alerts** and allow notifications. **Send a test** checks the whole path.

**Firewall (Linux with firewalld, for example Fedora):** the Tailscale interface has its own firewall zone, and the port has to be opened there, not only in the normal zone: `sudo firewall-cmd --permanent --zone=<zone of tailscale0> --add-port=48731/tcp && sudo firewall-cmd --reload` (find the zone with `firewall-cmd --get-active-zones`). If you change the **Port** setting in the Mods window, open the new port the same way; a closed port looks like "unable to connect to server" on the phone. The mod tries the next ports (48732, ...) when its port is taken, and those are closed too.

Pages opened earlier on `http://` and the old IP address stop working once HTTPS is on (the address changes), and an app has to be paired again for the new address.

## Which alerts

Choose them in the game's **Mods** window, on the Phone Remote page (each is a switch):

| Alert | When | Default |
|---|---|---|
| Queue events | Queue finished, a step failed, a safety rule paused the queue | on |
| Low HP | Under 35% while fighting (fires again only after it recovers above 50%) | on |
| Low on food | Out of combat food, or under 10 left, while fighting | on |
| Bank almost full | Fewer than 5 free slots | on |
| Farm ready | Crops became ready to harvest | off |
| Nothing is running | The character has been idle for N minutes | off |

An alert is sent once when its condition starts and again only after it has cleared. **Nothing is sent while a phone has the app open** (the page shows its own banner), so you do not get both. The game and the computer must be running: this is a remote for a game running on your computer, not a cloud service.

## More than one computer

Install the home screen app from one computer; add the others inside the app (name at the top, **Add computer**: paste the address from **Copy address** and the code from **Copy code**). Turning alerts on registers the phone with every paired computer: the app hands the first computer's push key to the others, so one notification subscription serves all of them. Alert titles end with the computer's name. Every computer needs HTTPS on, because the app is served over HTTPS and cannot call plain http addresses.

## What leaves your computer

Each alert is encrypted for your phone (Web Push, RFC 8291) and sent to your phone's push service (Apple, Google or Mozilla), which wakes the app. The push service sees that a message was sent and its size, not its content. The computer signs the request with its own key (VAPID), kept in `data/phone-remote/vapid.json`; the identity it announces is the project's web address, not you. "Sign out all phones" also removes every alert subscription.
