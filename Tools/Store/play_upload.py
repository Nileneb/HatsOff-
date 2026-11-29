"""AAB per Google Play Developer API in einen Test-Track laden.

Einmalig:  python3 -m venv Tools/Store/.venv && Tools/Store/.venv/bin/pip install -r Tools/Store/requirements.txt
Aufruf:    Tools/Store/.venv/bin/python Tools/Store/play_upload.py Builds/HutAb-beta-4.aab \
               --track internal --notes-de Docs/store/notes_de.txt --notes-en Docs/store/notes_en.txt
           --dry-run   lädt hoch und prüft, verwirft die Änderung aber (kein Commit)
           --draft     Release als Entwurf anlegen (in der Console von Hand freigeben)

Schlüssel: ~/.config/hutab/play-service-account.json (NIE ins Repo) oder --key <pfad>.
Hinweis: Die API kann keine App anlegen – der allererste AAB muss einmal von Hand in der Play Console hochgeladen werden.
"""
import argparse, os, sys

PACKAGE = "games.linn.hutab"
DEFAULT_KEY = os.path.expanduser("~/.config/hutab/play-service-account.json")


def read(path):
    if not path:
        return None
    with open(path, encoding="utf-8") as f:
        text = f.read().strip()
    if len(text) > 500:
        sys.exit(f"Release-Notes zu lang ({len(text)} > 500 Zeichen): {path}")
    return text


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("aab")
    ap.add_argument("--track", default="internal", help="internal | alpha (geschlossen) | beta (offen) | production")
    ap.add_argument("--notes-de")
    ap.add_argument("--notes-en")
    ap.add_argument("--key", default=DEFAULT_KEY)
    ap.add_argument("--draft", action="store_true")
    ap.add_argument("--dry-run", action="store_true")
    a = ap.parse_args()

    if not os.path.isfile(a.key):
        sys.exit(f"Service-Account-Schlüssel fehlt: {a.key}  (siehe Docs/PLAY_PUBLISH.md)")
    if not os.path.isfile(a.aab):
        sys.exit(f"AAB nicht gefunden: {a.aab}")

    from google.oauth2 import service_account
    from googleapiclient.discovery import build
    from googleapiclient.http import MediaFileUpload

    creds = service_account.Credentials.from_service_account_file(
        a.key, scopes=["https://www.googleapis.com/auth/androidpublisher"])
    edits = build("androidpublisher", "v3", credentials=creds, cache_discovery=False).edits()

    edit_id = edits.insert(packageName=PACKAGE, body={}).execute()["id"]
    print(f"Edit {edit_id} geöffnet")
    try:
        media = MediaFileUpload(a.aab, mimetype="application/octet-stream", resumable=True, chunksize=8 * 1024 * 1024)
        req = edits.bundles().upload(packageName=PACKAGE, editId=edit_id, media_body=media)
        resp = None
        while resp is None:
            status, resp = req.next_chunk()
            if status:
                print(f"  Upload {status.progress() * 100:.0f} %")
        code = resp["versionCode"]
        print(f"AAB hochgeladen: versionCode {code}")

        notes = [{"language": lang, "text": t} for lang, t in (("de-DE", read(a.notes_de)), ("en-US", read(a.notes_en))) if t]
        release = {"versionCodes": [str(code)], "status": "draft" if a.draft else "completed"}
        if notes:
            release["releaseNotes"] = notes
        edits.tracks().update(packageName=PACKAGE, editId=edit_id, track=a.track,
                              body={"track": a.track, "releases": [release]}).execute()
        print(f"Track '{a.track}': Release {release['status']}")

        if a.dry_run:
            edits.validate(packageName=PACKAGE, editId=edit_id).execute()
            edits.delete(packageName=PACKAGE, editId=edit_id).execute()
            print("Dry-Run: Edit geprüft und verworfen – nichts veröffentlicht.")
        else:
            edits.commit(packageName=PACKAGE, editId=edit_id).execute()
            print("Veröffentlicht (Commit). In der Play Console unter Testen → " + a.track + " sichtbar.")
    except Exception:
        try:
            edits.delete(packageName=PACKAGE, editId=edit_id).execute()
        except Exception:
            pass
        raise


if __name__ == "__main__":
    main()
