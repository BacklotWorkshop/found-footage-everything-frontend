# Found Footage: Everything Frontend

*Found Footage finds your files. No shaky camera required.*

An easy, customizable search window for [Everything](https://www.voidtools.com/), the very fast free file finder for Windows. Pick the search options you want, arrange them your way, and hide the rest. Then fill in a few boxes, press Enter, and the matching files open in Everything.

It finds any kind of file, not just video. It can't recover deleted files.

![The Found Footage search window](images/found-footage.png)

**This is a beta.** It works, but expect a few rough edges.

## What it does

- **Customizable search options.** Drag the ones you use onto your own pages, in any order, and hide the rest.
- **Search by** name, extension, folder, size, date, file type, the text inside files and more.
- **File groups** such as Audio, Video and Pictures, which you can edit or add to.
- **Saved searches** you can run again in two clicks.
- **Export to CSV**, a list you can open in Google Sheets or Excel.
- **Total Commander:** if you have it, send the results to a new tab.
- **Light and dark** colors.

## What it doesn't do

- It never changes, moves or deletes the files it finds.
- It doesn't connect to the internet. It only opens a web page if you click a link.

## What you need

- Windows 11. Windows 10 will probably work, but it hasn't been tested yet.
- [Everything](https://www.voidtools.com/downloads/) 1.4.1 or newer, installed separately. The "Lite" version won't work.

Found Footage is in English only for now.

## Get started

1. Install [Everything](https://www.voidtools.com/downloads/) and let it finish listing your files.
2. Download the newest Found Footage zip from [Releases](https://github.com/BacklotWorkshop/found-footage-everything-frontend/releases).
3. Unzip it into a folder of its own, such as `C:\FoundFootage`.
4. Double-click `FoundFootage.exe`, fill in any boxes you like, and press Enter.

There's no installer. To remove Found Footage, delete its folder. The guide lists the two other places it may leave files.

## Windows may show a SmartScreen warning

The first time you run Found Footage, you may see a screen that says "Windows protected your PC." That's Microsoft Defender SmartScreen, a Windows security feature. It appears because Found Footage is new and isn't digitally signed, so Windows doesn't recognize it yet.

The screen doesn't mean Windows found a virus or other malware. It doesn't prove a program is safe either. On some PCs, Windows 11's Smart App Control may block Found Footage completely.

If Found Footage gets some traction, I'll look into getting it signed. Until then, we're stuck with the dreaded SmartScreen warning.

Whether to run it is your call. All the source code is here if you'd like to look it over or build it yourself.

Learn more: [Microsoft's explanation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation) (technical) or [How-To Geek's plain-English version](https://www.howtogeek.com/123938/htg-explains-how-the-smartscreen-filter-works-in-windows-8) (older, but easier to read).

## Help

- **[Found Footage Guide.txt](Found%20Footage%20Guide.txt)** covers everything in detail: tips, known problems and how to remove it. It's in the download too.
- **[CHANGELOG.md](CHANGELOG.md)** lists what's new in each version.
- **Found a bug or have an idea?** Open an [issue](https://github.com/BacklotWorkshop/found-footage-everything-frontend/issues). Issues are public, so check your screenshots for private file names first.

Found Footage is a free hobby project. I read bug reports when I can, but I can't promise fixes, new features or replies. Ideas are welcome, but I'm not accepting code right now.

## How it was made

Directed by a human with ADHD, coded by Claude, an AI made by Anthropic. The full story is in the guide.

## Thanks

- **[Everything](https://www.voidtools.com/)** by voidtools, which does all the searching.
- **[Locate32](https://locate32.cogit.net/)** by Janne Huttunen, which inspired the creation of this front end.
- **[Total Commander](https://www.ghisler.com/)** by Ghisler Software, which can show the results.

Found Footage isn't made or endorsed by the makers of any of these programs, and it doesn't include any of their files.

## License

[MIT](LICENSE). Use it, change it and share it. Just keep the license notice with it.
