/*
 * The 3DS side of a DS CIA: tells nds-bootstrap which file of the SD card to start and reboots into the DS mode bootstrap title.
 * Based on the forwarder of YANBF v1.6.3, Copyright (C) 2022-present lifehackerhansol, MIT License (see NOTICE).
 *
 * romfs:/path.txt  the ROM is a file the user keeps on the card: the line is handed over as it is.
 * romfs:/vc.txt    the ROM is inside the installed title: find it, check that the keys that made the CIA are this console's,
 *                  and say where the save goes (romfs:/sdcard.nds is the forwarder that knows how to read that).
 */
#include <dirent.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/types.h>
#include <3ds.h>

#define NTR "sdmc:/_nds/ntr-forwarder"
#define SAVES "sdmc:/3ds/nds/saves"
/* nds/build.sh ends our sdcard.nds with this and a hash of it; a DS loader reads only what the header lists, so it never sees it */
#define TAG "NSUI-SDCARD:"
#define TAG_SIZE 28
/* the build before the tag has only this path in it; taken for the user's, it would overwrite the copy of theirs */
#define UNTAGGED "sd:/_nds/ntr-forwarder/save.txt"

static const char *error = NULL;

static bool writeText(const char *path, const char *text)
{
	static char old[1024];
	FILE *file = fopen(path, "r");
	if (file) {
		size_t n = fread(old, 1, sizeof(old) - 1, file);
		fclose(file);
		old[n] = 0;
		if (strcmp(old, text) == 0) return true;
	}
	file = fopen(path, "w");
	if (!file) return false;
	bool ok = fputs(text, file) >= 0;
	return fclose(file) == 0 && ok;
}

static bool exists(const char *path)
{
	struct stat s;
	return stat(path, &s) == 0;
}

/* Writes beside the target and renames, so that a power cut never leaves half a file behind. */
static bool copyFile(const char *from, const char *to)
{
	static char buffer[0x8000];
	char part[1024];
	snprintf(part, sizeof(part), "%s.part", to);
	FILE *in = fopen(from, "rb");
	if (!in) return false;
	FILE *out = fopen(part, "wb");
	if (!out) { fclose(in); return false; }
	size_t n;
	bool ok = true;
	while ((n = fread(buffer, 1, sizeof(buffer), in)) > 0)
		if (fwrite(buffer, 1, n, out) != n) { ok = false; break; }
	ok = ok && !ferror(in);
	fclose(in);
	ok = fclose(out) == 0 && ok;
	if (ok) { remove(to); ok = rename(part, to) == 0; }
	if (!ok) remove(part);
	return ok;
}

/* The last bytes of a sdcard.nds: true when they are our tag. */
static bool readTag(const char *path, char tag[TAG_SIZE])
{
	FILE *file = fopen(path, "rb");
	if (!file) return false;
	bool ok = fseek(file, -TAG_SIZE, SEEK_END) == 0 && fread(tag, 1, TAG_SIZE, file) == TAG_SIZE &&
	          memcmp(tag, TAG, strlen(TAG)) == 0;
	fclose(file);
	return ok;
}

static bool isUntaggedBuild(const char *path)
{
	static char data[0x200000];
	FILE *file = fopen(path, "rb");
	if (!file) return false;
	size_t size = fread(data, 1, sizeof(data), file), length = strlen(UNTAGGED);
	fclose(file);
	for (size_t i = 0; i + length <= size; i++)
		if (data[i] == UNTAGGED[0] && memcmp(data + i, UNTAGGED, length) == 0) return true;
	return false;
}

/*
 * Puts our sdcard.nds on the card when it is not there yet. Only the tags are read, so this costs nothing on the next starts.
 * A sdcard.nds without a tag is the user's own (maybe updated since): ours hands every other forwarder to it.
 */
static bool installForwarder(void)
{
	char mine[TAG_SIZE], card[TAG_SIZE];
	if (!readTag("romfs:/sdcard.nds", mine)) { error = "The CIA is damaged (sdcard.nds)."; return false; }
	bool ours = readTag(NTR "/sdcard.nds", card);
	if (ours && memcmp(card, mine, TAG_SIZE) == 0) return true;
	/* read once: from the next start on the file on the card has a tag */
	if (!ours) ours = isUntaggedBuild(NTR "/sdcard.nds");
	if (!ours && exists(NTR "/sdcard.nds") && !copyFile(NTR "/sdcard.nds", NTR "/sdcard.nds.orig")) {
		error = "Could not keep a copy of sdcard.nds.";
		return false;
	}
	if (!copyFile("romfs:/sdcard.nds", NTR "/sdcard.nds")) { error = "Could not write sdcard.nds."; return false; }
	return true;
}

/* The installed file is below one of the ID1 folders of this console; at the given offset it must hold the ROM's bytes. */
static bool findRom(const char *id0, const char *path, long offset, const char *expected, char *out, size_t outSize)
{
	char base[96];
	snprintf(base, sizeof(base), "sdmc:/Nintendo 3DS/%s", id0);
	DIR *dir = opendir(base);
	if (!dir) { error = "This CIA was made with the keys of\nanother console (or another SD setup)."; return false; }
	bool seen = false, found = false;
	struct dirent *entry;
	while (!found && (entry = readdir(dir)) != NULL) {
		if (strlen(entry->d_name) != 32) continue;
		char full[512];
		snprintf(full, sizeof(full), "%s/%s%s", base, entry->d_name, path);
		FILE *file = fopen(full, "rb");
		if (!file) continue;
		seen = true;
		u8 bytes[0x20];
		char hex[0x41];
		if (fseek(file, offset, SEEK_SET) == 0 && fread(bytes, 1, sizeof(bytes), file) == sizeof(bytes)) {
			for (int i = 0; i < 0x20; i++) snprintf(hex + i * 2, 3, "%02x", bytes[i]);
			found = strcmp(hex, expected) == 0;
		}
		fclose(file);
		if (found) snprintf(out, outSize, "sd:%s", full + strlen("sdmc:"));
	}
	closedir(dir);
	if (!found) error = seen ? "The installed game does not decrypt:\nmake the CIA again with this console's\nboot9.bin and movable.sed."
	                         : "The game inside this title was not\nfound. Install the CIA again, to the SD.";
	return found;
}

/*
 * The installer takes a content only with a title header at its start, so the CIA carries one where the ROM's first bytes
 * go. They are put back on the card the first time, and the installed file is then the ROM.
 */
static bool restoreHeader(const char *rom)
{
	u8 want[0x200], have[0x200];
	char path[640];
	snprintf(path, sizeof(path), "sdmc:%s", rom + strlen("sd:"));
	FILE *source = fopen("romfs:/header.bin", "rb");
	bool ok = source && fread(want, 1, sizeof(want), source) == sizeof(want);
	if (source) fclose(source);
	FILE *file = ok ? fopen(path, "rb") : NULL;
	ok = file && fread(have, 1, sizeof(have), file) == sizeof(have);
	if (file) fclose(file);
	if (ok && memcmp(have, want, sizeof(want)) != 0) {
		file = fopen(path, "r+b");
		ok = file && fwrite(want, 1, sizeof(want), file) == sizeof(want);
		if (file) ok = fclose(file) == 0 && ok;
	}
	if (!ok) error = "Could not finish the installed game.";
	return ok;
}

static bool startInstalled(FILE *vc)
{
	/* console folder, installed file, where to check it, what is there, save name, old save folder */
	static char line[6][512];
	for (int i = 0; i < 6; i++) {
		if (!fgets(line[i], sizeof(line[i]), vc)) { error = "The CIA is damaged (vc.txt)."; return false; }
		line[i][strcspn(line[i], "\r\n")] = 0;
	}
	char rom[640], save[640], old[1200], new[1200];
	if (!findRom(line[0], line[1], atol(line[2]), line[3], rom, sizeof(rom))) return false;
	if (!restoreHeader(rom)) return false;

	if (!exists(SAVES)) {
		mkdir("sdmc:/3ds", 0777);
		mkdir("sdmc:/3ds/nds", 0777);
		mkdir(SAVES, 0777);
	}
	/* a save made while the ROM was a file of the card comes along once; the original stays */
	snprintf(old, sizeof(old), "sdmc:%s/%s.sav", line[5] + strlen("sd:"), line[4]);
	snprintf(new, sizeof(new), SAVES "/%s.sav", line[4]);
	if (!exists(new) && exists(old) && !copyFile(old, new)) { error = "Could not copy the old save."; return false; }

	if (!installForwarder()) return false;

	snprintf(save, sizeof(save), "sd:/3ds/nds/saves/%s", line[4]);
	if (!writeText(NTR "/save.txt", save) || !writeText(NTR "/path.txt", rom)) { error = "Could not write to the SD card."; return false; }
	return true;
}

static bool startFromCard(void)
{
	static char line[1024];
	FILE *file = fopen("romfs:/path.txt", "r");
	if (!file || !fgets(line, sizeof(line), file)) { error = "The CIA is damaged (path.txt)."; if (file) fclose(file); return false; }
	fclose(file);
	if (!writeText(NTR "/path.txt", line)) { error = "Could not write to the SD card."; return false; }
	return true;
}

int main(void)
{
	romfsInit();
	nsInit();
	amInit();
	if (!exists(NTR)) {
		mkdir("sdmc:/_nds", 0777);
		mkdir(NTR, 0777);
	}

	FILE *vc = fopen("romfs:/vc.txt", "r");
	bool ready = vc ? startInstalled(vc) : startFromCard();
	if (vc) fclose(vc);

	if (ready) {
		/* only seen if the reboot below does not happen */
		error = "Failed to launch CIA.\n\nPlease reinstall bootstrap.cia from\nYANBF release.";
		AM_TitleEntry bootstrap;
		u64 tid = 0x0004800546574452;
		if (R_SUCCEEDED(AM_GetTitleInfo(MEDIATYPE_NAND, 1, &tid, &bootstrap)))
			NS_RebootToTitle(MEDIATYPE_NAND, tid);
	}

	gfxInitDefault();
	for (u32 i = 0; i < 60; i++) gspWaitForVBlank();
	consoleInit(GFX_TOP, NULL);
	printf("%s\n\nPress START to exit.", error);
	while (aptMainLoop()) {
		gfxFlushBuffers();
		gfxSwapBuffers();
		gspWaitForVBlank();
		hidScanInput();

		if (hidKeysDown() & KEY_START) break;
	}
	romfsExit();
	nsExit();
	amExit();
	gfxExit();
	return 0;
}
