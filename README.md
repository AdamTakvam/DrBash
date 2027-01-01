[![License](https://img.shields.io/github/license/AdamTakvam/DrBash)](https://github.com/AdamTakvam/DrBash)
[![Tests](https://github.com/AdamTakvam/DrBash/actions/workflows/tests.yml/badge.svg)](https://github.com/AdamTakvam/DrBash)
[![ShellCheck Can Kick Rocks](https://img.shields.io/badge/ShellCheck-can_kick_rocks-yellow)](https://github.com/AdamTakvam/DrBash)
[![ChatGPT](https://img.shields.io/badge/ChatGPT-4.1--Approved-blueviolet?style=flat)](https://github.com/AdamTakvam/DrBash)


# Dr. Bash v0.7
Are you tired of the Python guys and those weird Java guys making fun of you because you're not a "real programmer"?
Well, I am a "real programmer" who needed to do some non-trivial shell scripting one day and was appalled by so many things about the way Bash works. So I created Dr. Bash to enforce many best practices and to give your scripts not only a pile of powerful functions but also a proper structure so that it feels much more like a real programming language. 
Unfortunately, it's still Bash. I can't make Bash fundamentally work differently, but I pushed it to its limits.

ChatGPT 5 has written scripts on Dr. Bash and says it's much easier than without it. It even called the Dr. Bash libraries 'sane' and 'helpful abstractions', including some 'oddly-specific functionality'.

Is there a learning curve to use Dr. Bash? Well, yeah, of course. Dr. Bash isn't just a pile of scripts. It's a platform for building professional-grade Bash scripts. But you've got the docs right here, there are lots of example scripts that get installed with it, including a very powerful media library manager that is a whole collection of scripts that work in tandem. Be sure to install the full version to get all of that.

ProTip: Kick learning curves in the balls by pointing your favorite coding LLM at this README file and the ones in each of the subdirectories. It'll slurp them up and then you can just ask it whatever you want to know about how to use Dr. Bash!

## ASSumptions 
These scripts are only intended to work correctly on Debian (and derivatives thereof... Yes, Ubuntu is a derivative of Debian) with the latest Bash 5.x version at the time of any given release. I'm not aware of any incompatibilities with Bash 4.3+. But I'm also not actively validating the scripts on that version, so YMMV. However, I can assure you that any version of Bash older than 4.3 will cough up its own liver trying to run Dr. Bash.

Dr Bash Release             Validated Bash Version(s)
---------------             -------------------------
0.6                         5.2
0.7                         5.2

If you find a bug and you're running something else (e.g. RedHat, Suse, etc), you must verify it on this setup before logging it. Otherwise, it will fall under "ports" which is not really a thing unless you want to make it a thing. 

Basically, I'm just one guy and it's really late in the game to be writing a better shell scripting environment, so I'm not assuming that anyone will fall in love with this platform (and motley collection of shell scripts) to the point that they're motivated to make a big deal out of it by adding support for every Linux distro under the sun. So it is what it is. If I'm wrong, hey, that would be cool too!

## Installation

### For users of this project:
* Download the latest released version. If you checkout the repo, some things will certainly be broken.
* Unzip the downloaded file
* Run `./install`
** The installer asks whether you want the media management module, because it's huge and complex. `./install -M` says no for you.
** If you say yes, it asks where you watch your videos: on other computers (client/server), right there (stand-alone workstation), or both. A stand-alone workstation doesn't get the Samba part below.
** It also asks which user and group should own your media files (and creates them if they don't exist). If you don't have Samba, it installs it and offers to share your media repository, read-only, so that your Windows workstations can play the playlists that findvideo makes. If you already have Samba, it doesn't touch it.
** Hate questions? `./install -a` (or `--auto`, `-q`, `--quiet`) answers all of them for you: media module, `~/Videos` as your media repository, and the lines in your ~/.bashrc. `./install -a=PATH` uses PATH as your media repository instead. Add `-M` and you get no media module, still no questions.
* Follow any additional instructions that the installer may provide
** Primarily: your settings and environment variables are in `~/.config/DrBash/*.conf`, and your ~/.bashrc needs a few lines that read those files. The installer offers to add them, or you can do that sort of thing wherever you like.
* Changed your mind? `./install -u` takes it all back out, and `./install -up` takes your settings with it, no questions asked (see the FAQ for how we feel about that). Your ~/.bashrc stays as it is.

### For contributors to this project:
* Clone this repo then run `./install-dev.sh` from it. Dr. Bash then runs straight from your clone: `/usr/local/DrBash` links to it. The installer builds the .NET programs (it installs the .NET 10 SDK if you don't have it), runs ./mkbinlink to create symlinks in `/usr/local/bin` to the executable scripts and programs in this repo, and writes everything it did to `install.log`. You get the media module whether you like it or not, with `~/Videos` as the media repository. You're a developer: change it in `~/.config/DrBash/media-scripts.conf` if you don't like it. It still asks whether you want Visual Studio Code and the ~/.bashrc lines. `./install-dev.sh -a` (or `--auto`, `-q`, `--quiet`) says yes to both, and `-a=PATH` sets your media repository too.
* Create `~/bin` as a symlink to `/usr/local/bin` (`ln -s /usr/local/bin ~/bin`), ensure that `~/bin/` is in your path, and Bob's your uncle. (I'm not really that old; I just think it's funny)
* Refer to the Scripts section below for a summary of what the most significant scripts do.
* Check for README.md files in the subdirectories for a technical description of every single script
  * If no README files exist in the subdirectories, that's because the planned tool to generate them has not been built yet

### FAQ
Q. Where on my system does this supposed 'framework' install itself?
A. Upon installation, Dr. Bash rudely smears its own entrails across the bin/, lib/, src/, and env/ subdirectories of /usr/local/.

Q. What if I already have stuff in those directories?
A. Then you best look the F out! No, I'm kidding. In the unlikely event that you already have files with the same name in one of those directories, the install will fail without clobbering them.

Q. How do I upgrade Dr. Bash to a newer version?
A. I have no idea. Currently, there's only one version, so you really don't need to worry about this right now.

Q. How do I uninstall Dr. Bash?
A. Very carefully. I joke but it's also true. If you've written scripts on Dr. Bash, you're pretty much married to it now. That's the thing about libraries and frameworks. But I get it, some people are allergic to awesomeness and will need it out of their space. Those people can now run `./install -u` and wash their hands of it.

Q. Regarding uninstallation, what if I have other things in those directories alongside Dr. Bash?
A. Then you won't have those things anymore. Look, once you're no longer a Dr. Bash user, you're not my problem anymore. I only care about dedicated Dr. Bash users. You can uninstall using fdisk for all I care. The point is, when you use Dr. Bash, you can experience the peace of mind that comes with having at least one person in this world care about you! The moment you decide to uninstall, you're dead to me. (Fine, `./install -u` only takes out what Dr. Bash put there. My point stands.)

## Usage
How the scripts are used varies depending on the directory they are found in:

* Root of repo: These are scripts related to packaging and installing the platform itself as well as some files to help make developing new scripts on the platform as painless as possible.

* lib : These scripts are intended to be sourced by other scripts in order to provide library-like functionality.
  
* env: The scripts in this subdirectory are intended to be sourced into your environment to be used. I suggest adding a `for` loop (warning: the `source` command doesn't always work how you might expect with wildcards) to your `.bashrc` so that they will always be available as any other built-in commands. Here's the copy-pasta for you:

```
for script in /usr/local/env/*; do
  source $script
done
```
* *.shd/: These are scripts born of necessity related to the area of system administration indicated by the directory name. After completing the installation steps described above, you can run them by just specifying the filename without the .sh extension (as they appear in `~/bin`). These should all be relatively complete and mature top-level scripts with their own help (-h) and everything. So approach them as any other software you install via packages.


# Upcoming Features (no release date commitments)
* Finish out the template script.
* Get `explain-this.sh` working to generate README files dynamically for the subdirectories by pulling metadata from the scripts (like a doxygen sort of thing).
* Create a new base library `lib/help.sh` which is anticipated to be necessary to implement `explain-this.sh` the way I want to.
* Create and install actual manpages for this stuff.
* Package as a `.deb` and perhaps trick someone into hosting it for me.
* Create a self-diagnostic to make sure everything is installed right and call out any possible configuration errors. (aka. Deliver warm fuzzies)
* Create a master test runner that executes all of the functional test scripts in the repo. (CI already runs them all, but there's no local runner yet.)
* Continue development on the media management platform. I've gotten as far with it as I can with Bash and it's definitely usable in its current form. So, I started to develop the deduplication logic in Python. But I really don't have a compelling reason to learn Python, especially when I already know C# inside and out. So all future media platform development will be in C#. Sorry, not sorry.

# Executable Scripts
To get you oriented, here is a brief overview of the scripts in the root of the repo as well as the `*.shd/` subs generally. A detailed description of the `lib/` and `env/` subs can be found further down in this epic document.
For information on the scripts in the `*.shd/` subs, refer to the README files in those respective subs.
For a more detailed explanation of exactly what each script does, simply run it with the `-h` and all will be revealed.
One near-term goal is to automate the generation of README files for each of the `*.shd/` subdirectories. `lib/` and `env/` will be automated eventually, but that's a different task due to the nature of those files.

Naming Convention: 
* The directories named with a `.shd` extension contain scripts that were written on the platform. 
* The directories lacking the extension are part of the platform itself.

Remember, after running `install` or `mkbinlink` you don't need to include the ".sh" extension to run any of these scripts nor do you need to be in the directory where they reside.

To learn about all of the options and syntactical details, run the desired script with the `-h` parameter.

## /
* debug.sh : A simple script to easily run any script you name in the bash debugger. You need to run this one directly with some ./ love because - unlike the *.shd/ scripts - this one isn't in your $PATH. [stable]
* explain-this.sh : A tool that dynamically interrogates the scripts in this collection and extracts summaries of their functionality, which it then collates and displays to the user as a README-style document. [WIP]
* mkbinlink.sh : Part of the installation process, but also helpful if you develop new scripts. It creates a symlink in `$DRB_BIN` (default: `/usr/local/bin`) pointing to the script file you indicate. It also handles file permissions, making sure your script is executable, and generally just helps ensure that you don't mess it up because it's easier than you think! Unlike the scripts in the *.shd/ subs, you've got to run this one with a full path to it. It's highly recommended to change to the repo root and give it the old ./ treatment. [stable]
* script.template.sh : An example script that for anyone wanting to write a script leveraging this platform to be able to simply copy and get right to work with all of the platform-specific stuff already taken care of. [WIP]
* template.sht : This is a different approach to script templating. This one accomplishes much the same goal as script.template.sh, but in a different way. This template is intended to be sourced. It provides many common functions, but delegates the custom parts to the developer by way of prescribed functions that must be implemented. It is currently experimental. [WIP]
* hello-drbash.sh : The smallest possible working Dr. Bash script. Start here if you just want to see the moving parts.
* build.sh : Packages the repo into the release tarball (`./build.sh package|clean`).
* install-dev.sh : The installer for developers: Dr. Bash runs straight from your clone of the repo. Use it instead of `./install`.
* docgen-lib.sh : Generates Markdown documentation from the structured comments in a library file (e.g. `./docgen-lib.sh lib/logging.sh > LOGGING.md`). [WIP]
* libgen.sh : Generates global include files. For Dr. Bash developers only. [WIP]
* resource.sh : Re-sources a library file into your current shell while you're developing it. You must source this one, not run it.

## grav.shd
A collection of commands to help automate the provisioning and use of Grav CMS. WordPress is a scam and it sucks.

## media.shd/
A suite of utilities for managing a large library of media files. What constitutes a "large" library? My test library stands at over 6,000 titles, so at least that many!
Status:
* Ingest: Complete / Stable
* Deduping: Experimental (now handled by VideoDeduper, a C# tool installed as `media-dedupe` with the full edition. See `media.net/VideoDeduper/README.md`.)
* Indexing: In Development
* Search: Primitive / Stable (`findvideo`. Its C# port is installed as `findvideo.net` with the full edition. See `media.net/FindVideo/README.md`.)

## net.shd/
A set of utilities for wresting control of your network when you have far too many network adapters.

## serial.shd/
One word: Cisco<br>
But certainly can be useful for any appliance with a serial port interface.

## system.shd/
A collection of commands to make life as a system administrator more palatable.

## zfs.shd/
It may be the best file system ever, but there's always room for some tweaks.

# Philosophy

What you're looking at is a scripting framework built in Bash for creating a suite of utilities with a common look and feel as well as a structured methodology for development. So, naturally you're going to hate it at first. It's the irony of the fact that offering capabilities to people also requires introducing usability limitations. So you're going to have to take a moment and read this to be able to understand what's going on.

ChatGPT has reviewed much of this code and it says that I'm taking Bash scripts somewhere that they were never intended to go. I appreciate the compliment. But I'm really just trying to make Bash follow proper programming conventions and structures as much as possible. So you'll note the use of abstractions, inheritance, separation of concerns, data-driven development and all sorts of goodies like that.

To that end, the most important scripts are located in the 'lib/' directory. This is your new Base Class Libraries (BCL). In here, you will find your logging subsystem (logging.sh), a runtime abstraction (run.sh) that integrates with logging to create a sandbox-type experience, general helper utilities (general.sh), and some specialized utilities (see next section).

# The Base Class Libraries (lib/)
These are the scripts located in 'lib/'. They form the basis for all of the other scripts in this collection.

## drbash.sh
This is the main entry point to the platform and the one file you should include. It loads every other library for you, in the right order.

* Copy-pasta: `source ${DRB_LIB:-/usr/local/lib}/drbash.sh`
* What happens when I source it? It checks that you're on Linux, on a Debian-based distro, and running Bash 4.3 or newer, and complains loudly if you aren't. Then it loads `cli.sh`, `general.sh`, `version.sh`, `config.sh`, and `logging.sh`, followed by everything else in `lib/`. If `DRB_EDITION` is `Full`, it also loads the media libraries from `$DRB_MEDIA_LIB`.
* It also defines `=`, Dr. Bash's own version of `source`. Yes, really. Fight me.
* Return codes: `drbash.sh` defines the exit code ranges that the whole platform uses. 0 is success, 1-9 is a general error, 10-19 means the user interrupted, 20-29 means there was nothing to do, 30-39 means a dependency or resource is missing, and 90-99 means the programmer didn't program correctly.

## run.sh
The runtime abstraction. This is how your script runs anything that isn't in your script.

* Sources: [nothing] (load it via `drbash.sh`, which provides the logging and sudo helpers it needs)
* What happens when I source it? Nothing.
* What does this file provide? This file gives you a much more capable environment for reliably executing other programs, scripts, commands, functions, built-ins, etc. If the code isn't in your script, but it is located elsewhere, just place the word 'Run' before the normal command with all of its parameters just like you normally would and let the framework handle it. Your parameters are passed through exactly as you gave them: spaces, quotes, `$`, and all.
* Privileges: `Run -u` runs as you, `Run -r` runs with sudo, and plain `Run` uses sudo if you have it. Shell functions can't be run through sudo, so they always run as you.
* "I don't get it. I can run things just fine now!" Sure, because it's your computer and you've got it all setup just the way it needs to be. So of course you can. But is my computer setup to run your stuff? How do you know? If it's not, what are you going to do about it? That's what `Require` is for. If you write a script that requires 'ffmpeg', for example, `Require ffmpeg` will check whether 'ffmpeg' is installed. If it isn't, it will install it. (Or use `Require -die ffmpeg` to bail out instead of installing it.) And `CanRun` tells you whether `Run` will be able to find a command before you try. You see? There's more to this than you thought, huh? Trust the libraries. They've got your back!
* Debug mode: logging.sh includes the concept of a debug mode which can be set by passing '-vv' to any script. Run.sh integrates with this to provide a simulation mode where anything passed in to 'Run' gets all the way to the point of being executed, but at the last moment the command that would have been executed gets logged instead. This provides a built-in way to perform dry runs of things that might alter other files or do things that take a minute to set back up again before you can do another test run.

## general.sh
A smattering of utility methods.

* Sources: [nothing] when sourced
* What happens when I source it? Nothing.
* What does this file provide? This is a collection of generally helpful little functions around sudoing (`HasSudo`, `IsRoot`), script structure (`IsSourced`, `RunMain`), and stuff like that. It's a short file; it's probably best to just take a quick peek at it.

## logging.sh
The logging subsystem. This is kind of the nexus of the whole thing. All roads lead to logging.sh.

* Sources: cli.sh
* What happens when I source it? It will ravage your command line arguments and parse out the ones related to logging. It's self-configuring so that you don't have to worry about it. But maintaining this abstraction does mean you have to do a few things in a very specific way... (see below)
* What does this file provide? Everything you need to log to the console or to the Systemd journal can be found here. There are four logging levels: Quiet, Normal, Verbose, and Debug. These are set automatically depending on whether the user specified -q, [nothing], -v, or -vv on the command line. There are functions for fancy formatting, colors, and all sorts of fun things. There's even an abstraction for reading user input that was recently added. 
* So what needs to be done a specific way? Mostly, your Help() function has to be carefully written to maintain the abstraction. Hopefully, by the time you read this, a script template will exist in the root of this repository with a working example of exactly what to do. If it isn't, then have a look at how one of the media scripts does it. media-merge.sh is a good example. If you want to see a very complex example, check out media-fixname.sh.

Essential functions:

* Log - Writes to the console (stdout). 
* LogError - Writes to the console (stderr)
* LogVerbose - Writes to the console if Verbose mode is active
* LogVerboseError - I think you can guess. We're not trying to trick you here.  ;-)
* LogDebug - Writes to the console if Debug mode is active
* LogDebugError - Rinse and repeat.
* LogParamsHelp - Call this from your Help() function to print the log-related parameters.
* Journal - Write to the SystemD Journaling subsystem
* LogTee - Write to both the console and Journal
* LogHeader - Will spit out whatever you pass into it in what appears to be bold face. Intended for situations where the header takes up the entire line.
* Header - Same as 'LogHeader' except used when you only want to emphasize a portion of the text on a line.
* LogTable - Accepts multiline input and renders it as a table using tab '\t' as the delimiter.
* ColorText - Renders whatever text you pass to it in the color you specify. Source this file from your shell and then run 'ShowColors' to see the options.

"Wait a second... why would you ever need to log an error at Verbose or Debug levels?" Great question! Logically, you probably wouldn't. But this isn't logic; this is Bash. In Bash, return values are printed like any other output to stdout and then redirected by the caller to avoid actually printing on screen. In such a method, if you want something to print to the screen, then you have no other choice but to direct it through stderr.

Notes:
* All of the Log* functions accept a message as a parameter or piped in.
* All of the Log* functions know how to render control characters (e.g. '\n')

## arrays.sh
A collection of powerful methods for serializing, deserializing, and making bulk edits to arrays.

* Sources: [nothing]
* What happens when I source it? Nothing.
* What does this file provide? A collection of powerful methods for serializing, deserializing, and making bulk edits to arrays.

## The rest of lib/
`drbash.sh` loads all of these for you, so you rarely need to think about them individually.

* cli.sh - Command-line parameter parsing (`ParseParameters`, `CombineParams`, `SeparateParameters`, `GetParamName`, ...) and the `=` command.
* version.sh - `DRBASH_VERSION`, the release version. `drbashctl -v` shows it.
* config.sh - Reads `$DRB_DATA/global.conf` and provides `ConfigGet`/`ConfigSet` plus the default value of every setting. Note: it exits if `global.conf` doesn't exist. An empty file is fine.
* string.sh - String helpers: `Split`, `Trim`, `GetChars`, base64, and a lengthy rant about IFS.
* datatypes.sh - Figure out what type a variable actually is (string, integer, array, or dictionary).
* input.sh - Reading user input, including vi-style line editing.
* help.sh - Standardized formatting for help text.
* reflection.sh - Functions for interrogating your own scripts. If that makes your head hurt, just close the file and step away.
* diagnostics.sh, files.sh, net.sh - Small collections of debugging, file, and network-interface helpers.
* test.sh - The assertion helpers used by the functional tests. Not loaded by `drbash.sh`.

# The Environment Commands
These scripts are intended to be sourced into one's environment - usually in ~/.bashrc - to serve as complementary commands to the ones Bash natively provides. As such, the script files themselves are of little interest. The important part is the commands themselves, of which there can be many per file. So, let's dig in...

# Environment Variables
You're going to want these defined in your shell. The installer writes them to `global.conf` (and the media ones to `media-scripts.conf`) in `~/.config/DrBash`, and offers to add the lines to your ~/.bashrc that source those files:

* DRB_LIB - The library directory. The installer sets it to `/usr/local/DrBash/lib`
* DRB_SRC - Where the scripts are installed. The installer sets it to `/usr/local/DrBash`
* DRB_ENV - The environment scripts. The installer sets it to `/usr/local/DrBash/env`
* DRB_BIN - Where the command symlinks go. Default: `/usr/local/bin`
* DRB_DATA - This is where your config files will be. Default: `~/.config/DrBash`. The installer moves the settings there from `~/.DrBash`, where they were before
* DRB_EDITION - `Full` or `Lite`. Set to `Full` to have `drbash.sh` load the media libraries too.

Much of the code assumes these are set, so do set them.

If you install the media module, the installer also gives you these, in `media-scripts.conf`:

* DRB_MEDIA_LIB - The location of the media libraries (`media.lib/`). The media scripts load their libraries from here. The installer sets it to `/usr/local/DrBash/media.lib`
* DRB_MEDIA_NET - The location of the media .NET programs. The installer sets it to `/usr/local/DrBash/media.net`

The media settings go in `$DRB_DATA/media-scripts.conf`. The installer writes one with all of them, and your media repository (it asks you for that one). Each one is optional and has a default:

* DRB_MEDIA_REPO - This is your main media repository. Default: `~/Videos`
* DRB_MEDIA_STAGING - Where new media lands before it's processed. Default: `<repo>/Staging`
* DRB_MEDIA_EXTS - File extensions that should be considered media files. media-fixname and media-merge leave every other file alone (media-fixname still offers to delete files that match its deletion patterns). Case doesn't matter. Default: `mp4 avi`
* DRB_MEDIA_PLAYLISTS - Where playlists are saved. Default: `~/Videos/Playlists`. The installer sets it to `Playlists` in your media repository, so that your workstations can get to them.
* DRB_MEDIA_MAP - Maps local paths to the paths your client machines use, for playlists. If the installer made a share for you, it sets this to the share's UNC path (`\\SERVER\Videos`). If your workstations map the share to a drive letter, change it to that.
* DRB_MEDIA_COMPACT, DRB_MEDIA_REPOSEARCH - Behavior toggles (true/false). Default: `true`
* DRB_MEDIA_SETUP - Where you watch your videos: `server` (on other computers, over the network), `workstation` (on this one) or `both`. It decides what findvideo's `l` makes: a playlist with the paths your other computers use, one with local paths for VLC, mpv and the like, or one of each (the local one is called `TITLE.local.m3u8`). Change it whenever your setup changes. Default: `server`
* DRB_MEDIA_PLAYER - What findvideo's `v` command plays videos with on this computer, e.g. `vlc` or `mpv --fs`. Default: `xdg-open`, which is whatever your desktop plays videos with
* DRB_MEDIA_USER, DRB_MEDIA_GROUP - The owner and group that process-media and the permissions script (setperms) give your media files. The installer asks for them. Defaults: you and `users`.

# Configuration Files
These are located in `$DRB_DATA`. You can open any of them in your editor with `drbashctl`.

* global.conf - (sourced) Global Dr. Bash settings. This one is required. The installer creates it with the environment variables above and these settings. If you already have one, it only adds the environment variables that are missing, and sets DRB_EDITION:
  * DRB_LOG_COLOR - Colored text in log messages. Installed as: `yes`
  * DRB_LOG_TIMESTAMPS - A timestamp on each log message. Installed as: `no`
  * DRB_LOG_LABELS - The log level (e.g. ERROR) on each log message. Installed as: `no`

  They take true/false, yes/no, or 1/0 in any case. Heads up: the logging library doesn't read them yet.

The rest are only necessary if you want to use the media-related scripts. Even then, all but media-scripts.conf are optional. If you install the media module, the installer creates media-scripts.conf and all of the .shdata files below (but never overwrites yours), each starting with a comment that says what it's for. Lines starting with `#` are comments in all of them.

Every .shdata file is a little Bash script that assigns one variable: a list (`abbr=( ... )`) or an associative array (`declare -A tagfixes=( ... )`), one entry per line between the parentheses. Got files from an older version, in the old one-entry-per-line format? The media scripts convert each one the first time they read it and keep your original next to it as `FILE.old`. The C# programs read both formats and never touch your files.

* media-scripts.conf - (sourced) An attempt to centralize what config can be centralized among the media scripts. Currently, it's just the collection of DRB_MEDIA_* settings mentioned above.
The next six are all for media-fixname, which fixes the title and the tags in one go. (It used to be two scripts, media-fixtitle and media-fixtags. The files kept their names.)

* media-fixtags-tagfixes.shdata - (sourced) Declares the associative array `tagfixes`: regular expressions as keys and literal strings as values. Used to correct manual entry errors in media file tags. The installer's version has a one-entry example: `declare -A tagfixes=(` / `  [favorite]='fav'` / `)`.
* media-fixtags-autotags.shdata - (sourced) Declares the associative array `autotags`, same format as media-fixtags-tagfixes.shdata, but the keys are regular expressions matched against the title (case doesn't matter) and the values are tags. When a key matches, its tag is added to that file's tags, before the tag fixes run. The installer's version is empty: `declare -A autotags=(` / `)`.
* media-fixtitle-abbr.shdata - (sourced) The list `abbr`, one single-quoted entry per line, of abbreviations or anything else that you want to always be in upper case in media file names. The installer's version has a starter list (HD, DVD, PG-13, etc.).
* media-fixtitle-delete.shdata - (sourced) The list `delete`: regular expressions that if matched against a filename will indicate that it should be deleted. Examples include stuff like '.crdownload', '.part', etc. The installer's version matches backup files (name ends in `~`) and partial downloads (`.part`). Patterns that would match every file name, like `()` or `.*`, are ignored with a warning.
* media-fixtitle-filler.shdata - (sourced) The list `filler`, basically the opposite of media-fixtitle-abbr.shdata. Anything you want to always be in lowercase gets listed here. These are usually filler words like "a", "in", "the", etc. Note: This does not apply to the first word in a title. The installer's version has a starter list of articles, conjunctions, and short prepositions.
* media-fixtitle-patterns.shdata - (sourced) The list `patterns`: regular expressions that will be removed from media filenames. This is different from delete that deletes all files with names matching the pattern. Instead this matches and removes substrings from titles. The installer's version is empty: `patterns=(` / `)`.

# Functional Tests
They exist! There's a suite for each of the core libraries in `lib/test.*.sh` (arrays, cli, config, datatypes, logging, run, and string) and one for trashcan, and GitHub Actions runs all of them on every push. Code coverage is still far from comprehensive, but every suite actually fails when it's supposed to now.

To run one, change to `lib/` and execute it:

```
cd lib
DRB_LIB=. ./test.logging.sh
```

The media scripts have their own suite, `media.lib/test.media.sh`, which CI also runs. It covers media-fixname, the other media scripts, and the config and data files the installer creates by running the real scripts against throwaway files. It sets up its own paths, so you can run it from anywhere:

```
bash media.lib/test.media.sh
```

Heads up: media-fixname will install exiftool if you don't have it.

The C# code has xUnit tests, which CI also runs. With the .NET 10 SDK:

```
dotnet test dotnet/Lib.Tests/DrDotNet.Lib.Tests.csproj
dotnet test media.net/DrMedia.slnx
```

The shared assertion helpers (`AssertEqual`, `AssertFail`, etc.) live in `lib/test.sh`.
There needs to be more of that sort of thing going on...

# FAQ

Q: What are derivatives of Debian?

The Linux ecosystem of operating systems is organized into "families" or "lineages". Families have a progenitor or "upstream distribution" that leads the way by starting with the Linux kernel and making all of the fundamental tooling and pathing decisions necessary to make the kernel into a full-fledged operating system.<br> 
Within a family, there may or may not exist derivatives of this upstream distribution. Other distributions or "distros" put their own spin on the upstream distro, but usually stop short of making any fundamental changes that would break script compatibility.

Q: That is quite a big assumption that you've based these scripts on. What if I'm inclined to expand the range of systems these scripts work on?

A: If you are running another distro, notice a script not working properly, are motivated to get the script working on that distro, and add proper conditional code to make your changes take effect only on the distros you've tested and certified the functionality on, then by all means issue a pull request for that shizz.<br> 
However, I'm not especially interested in backports to earlier versions of Bash prior to 4 because I'm well aware that I make heavy use of Bash-isms that didn't exist in Bash 3. So let's just let the past stay in the past, OK?

Q: Why can't I install these utilities as a package with apt?

A: Because we're just not that cool yet. Maybe one day..

Q: You say Bash, but will these run under 'ksh', 'zsh', or 'fish'?

A: Yes. The scripts in the .shd directories should run fine. They've had limited testing on zsh and they worked fine because the shebang line causes them to run under bash regardless of the shell used to invoke them. However, you could run into issues with sourcing the scripts in 'env/'. But if you meant whether the platform will work if sourced from a script running under some other shell, it certainly will not.

