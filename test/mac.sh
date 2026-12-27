#!/bin/bash
# Runs on GitHub's Mac: installs Logi Options+, puts the plugin into Logitech's own service and has it type into
# TextEdit. The copy tried here has the test door (src/TestDoor.cs), since no Logitech device is plugged in. The
# permission a person gives Options+ is written down for it, which a rented Mac allows.
set -u
mkdir -p out; OUT="$PWD/out"; WRONG=0
say() { echo "$(date -u +%T) $*" | tee -a "$OUT/log.txt"; }
within() { perl -e 'alarm shift; exec @ARGV' "$@"; }
se() { within 40 osascript -e "tell application \"System Events\" to $1" 2>&1; }
check() { if [ "$2" = "$3" ]; then say "RIGHT $1"; else WRONG=$((WRONG+1)); say "WRONG $1: [$2] instead of [$3]"; fi; }
until_there() { for _ in $(seq 40); do [ "$(se "$1" 2>/dev/null)" = true ] && { sleep 1; return 0; }; sleep 0.7; done; say "never came: $1"; return 1; }
DOOR="$HOME/text-snippets-test"
press() { local n; n=$(uuidgen); printf '%s' "$1" > "$DOOR/$n.tmp"; mv "$DOOR/$n.tmp" "$DOOR/$n.press"; }
# What TextEdit holds, with | for each line break (osascript ends its answer with one of its own).
typed() { se 'get value of text area 1 of scroll area 1 of window 1 of process "TextEdit"' | tr '\n' '|' | sed 's/|$//'; }
note() { : > "$HOME/$1.txt"; within 60 open -a TextEdit "$HOME/$1.txt"; until_there "exists window \"$1.txt\" of process \"TextEdit\"" || until_there "exists window \"$1\" of process \"TextEdit\""; until_there 'frontmost of process "TextEdit"'; }
say "$(sw_vers -productVersion) $(uname -m)"
brew install --cask logi-options+ 2>&1 | tail -3 | tee -a "$OUT/log.txt"
SERVICE=$(ls -d /Applications/Utilities/LogiPluginService.app /Applications/LogiPluginService.app 2>/dev/null | head -1)
for _ in $(seq 40); do [ -n "$SERVICE" ] && break; sleep 5; SERVICE=$(ls -d /Applications/Utilities/LogiPluginService.app /Applications/LogiPluginService.app 2>/dev/null | head -1); done
say "service: $SERVICE $(defaults read "$SERVICE/Contents/Info" CFBundleShortVersionString 2>/dev/null)"; ls /Applications /Applications/Utilities | grep -i logi | tee -a "$OUT/log.txt"
ID=$(defaults read "$SERVICE/Contents/Info" CFBundleIdentifier 2>/dev/null)
for client in "$ID" com.logi.cp-dev-mgr com.logi.pluginservice; do for service in kTCCServiceAccessibility kTCCServicePostEvent kTCCServiceListenEvent; do
  sudo sqlite3 "/Library/Application Support/com.apple.TCC/TCC.db" "INSERT OR REPLACE INTO access (service,client,client_type,auth_value,auth_reason,auth_version,indirect_object_identifier,flags) VALUES('$service','$client',0,2,4,1,'UNUSED',0);"
done; done; sudo killall tccd 2>/dev/null
PLUGINS="$HOME/Library/Application Support/Logi/LogiPluginService/Plugins"; mkdir -p "$PLUGINS"
echo "$PWD/bin/Release/" > "$PLUGINS/TextSnippetsPlugin.link"
pkill -f LogiPluginService; sleep 2; within 40 open "$SERVICE"
for _ in $(seq 60); do [ -f "$DOOR/loaded.log" ] && break; sleep 1; done
if [ ! -f "$DOOR/loaded.log" ]; then # why not
  ps -axo user,pid,command | grep -i logi | grep -v grep | cut -c1-250 | tee -a "$OUT/log.txt"
  find "$HOME/Library/Application Support/Logi" "/Library/Application Support/Logi" -maxdepth 5 2>/dev/null | head -80 | tee -a "$OUT/log.txt"
  screencapture -x -t jpg "$OUT/screen.jpg"; cp -R "$HOME/Library/Application Support/Logi/LogiPluginService/Logs" "$OUT/logs" 2>/dev/null
  ls ~/Library/Logs/DiagnosticReports 2>/dev/null | tee -a "$OUT/log.txt"; exit 1
fi
check "Logitech's service loads the plugin" "$([ -f "$DOOR/loaded.log" ] && echo yes)" yes
check "every action is in Logitech's list" "$(tr '\n' ' ' < "$DOOR/actions.log")" "ConnectSlashtype DisconnectSlashtype InsertSnippet InsertText OpenSnippets SaveSelection SnippetsFolder "
screencapture -x -t jpg "$OUT/loaded.jpg"
printf 'WHAT I COPIED' | pbcopy
note one; press 'text|Best regards,\nAnna "teh" npm i -D'; sleep 4
check "a text with a line break, exactly" "$(typed)" 'Best regards,|Anna "teh" npm i -D'
check "my own clipboard is back" "$(pbpaste)" "WHAT I COPIED"
note two; press 'text|{clipboard}: {date:yyyy}{cursor}!'; sleep 3; se 'keystroke "x"' >/dev/null; sleep 1
check "the clipboard, the date and the cursor" "$(typed)" "WHAT I COPIED: $(date +%Y)x!"
sleep 2; note three; for n in 1 2 3 4 5; do press "text|$n "; done; sleep 7
check "five presses without a pause" "$(typed | tr ' ' '\n' | grep . | sort | tr '\n' ' ')" "1 2 3 4 5 "
check "my own clipboard is still there" "$(pbpaste)" "WHAT I COPIED"
note four; press 'snippet|Thank you'; sleep 4; screencapture -x -t jpg "$OUT/textedit.jpg"
check "a ready-made snippet" "$(typed)" "Hi,||Thank you for your message. I'll look into it and get back to you today.||Best regards,|"
note five; press 'text|We ship every order within two days.'; sleep 4; se 'keystroke "a" using command down' >/dev/null; sleep 1; press save; sleep 4
check "selected text is saved under its first words" "$(cat "$DOOR/saved.log" 2>/dev/null)" "We ship every order within two"
check "its file" "$(cat "$HOME/Text Snippets/We ship every order within two.txt" 2>/dev/null)" "We ship every order within two days."
check "saving left my clipboard alone" "$(pbpaste)" "WHAT I COPIED"
note six; press 'snippet|We ship every order within two'; sleep 4; check "and it goes in" "$(typed)" "We ship every order within two days."
cp -R "$HOME/Library/Application Support/Logi/LogiPluginService/Logs" "$OUT/logs" 2>/dev/null
say "crash reports: $(ls ~/Library/Logs/DiagnosticReports 2>/dev/null | grep -ic logi)"
say "end, $WRONG wrong"; [ "$WRONG" = 0 ]
