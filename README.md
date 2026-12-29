<div align="center">

![You sit tall, and so does Tallfred. You slump, and Tallfred slumps. You sit up, and so does Tallfred.](docs/demo.gif)

# Tallfred, the posture giraffe

**A free, open-source posture reminder and slouch detector for Windows 11.**
**He slumps when you do, and sits up when you do.**

[![Build](https://github.com/Shuhaibshoib/tallfred-posture/actions/workflows/build.yml/badge.svg)](https://github.com/Shuhaibshoib/tallfred-posture/actions/workflows/build.yml) [![Latest release](https://img.shields.io/github/v/release/Shuhaibshoib/tallfred-posture?color=F2B01E)](https://github.com/Shuhaibshoib/tallfred-posture/releases/latest) [![MIT licence](https://img.shields.io/github/license/Shuhaibshoib/tallfred-posture?color=2F55E0)](LICENSE)

[**Download**](../../releases/latest) · [How it works](#how-it-works) · [Fits your desk](#it-fits-you-and-your-desk) · [Privacy](PRIVACY.md) · [Help out](CONTRIBUTING.md)

</div>

Tallfred is a wooden push-puppet giraffe who lives in the corner of your screen. He watches how you sit through your webcam and tells you when you slouch, lean in, or crane your neck, or simply reminds you to move if you'd rather not use a camera. Most reminders are easy to dismiss without noticing. A giraffe folding up next to your spreadsheet is not.

- **Private.** No account, no cloud, no networking code at all. Pictures are never saved, shown or sent.
- **Light.** A 17 MB installer. With the camera on it used about 95 MB of memory and 3% of one processor core on the test PC. No graphics card needed.
- **Yours.** He learns your own upright and your own slouch, so your height, build, chair and camera angle don't matter.
- **Live.** Prefer people to giraffes? Swap him for a 3D person who sits the way you sit, as you move: leaning, turning, slumping, or an empty chair when you leave.
- **Clear.** A 3D figure shows how to fix exactly what Tallfred noticed, step by step.
- **Free and open source,** under the MIT License.

![Tallfred's window: standing tall, fixing a forward head, sliding back up in the chair, and the desk check](docs/tallfred-screens.png)

## Install

1. Download **Tallfred-Setup** from the [latest release](../../releases/latest) and run it. It installs for you only and needs no admin rights.
2. Pull the string, choose with or without the camera, and show Tallfred your upright.

You need 64-bit Windows 11. Tallfred isn't code-signed yet, so Windows may show **"Windows protected your PC"**. Choose *More info*, then *Run anyway*, or [build it yourself](CONTRIBUTING.md). Each release is built by GitHub from the code here, with a checksum. Tallfred uses Microsoft's Windows App Runtime and offers the download if your PC doesn't have it.

## It fits you and your desk

| Your setup | What Tallfred does |
|---|---|
| Laptop, desktop with a webcam, or no camera at all | Uses the camera you plug in before the one in the lid. Without one, it keeps time and checks in with you. |
| Camera to the left or right | Learns from where the camera is. Look at your screen, not at the camera. |
| Two, three or more screens | Learns your upright for each, so turning to another screen isn't a slouch. |
| Office and home, docked and undocked | Remembers each one and switches by itself. |
| Standing desk, or a second chair | *Add a position* teaches Tallfred another upright. |
| Any height or build | Compares you only with yourself. The Desk page turns your height into chair, desk and screen heights to try. |
| A lean or tilt that is normal for you | Untick anything you don't want watched. |
| Wheelchair user, or a quiet office | *Seated only* keeps every movement in the chair. |

You can also change how strict Tallfred is, when and how often it speaks up, how long breaks last, how big it is, and what the 3D person looks like. Tallfred hides itself and stays quiet during presentations and full-screen films.

**How well tested is this?** Tried on a real webcam at a desk with the camera to one side of the main monitor. Three screens, docking and seated movements are tested in software only. If your desk is different, a [desk report](../../issues/new/choose) helps a lot.

## How it works

1. **Show it your upright.** Three seconds, for each screen you use.
2. **Show it your slouch.** That tells Tallfred where to draw the line for you, not for an average person.
3. **Work.** Tallfred looks every few seconds and mirrors you. After 25 seconds of slumping it says one short line, at most every four minutes. *Show me how* opens the matching 3D guide.
4. **Move.** Every 30 minutes it invites you to a 90-second break. Walking away counts too.

Tallfred never grades you against a perfect posture. There isn't one, and changing position often matters more than holding any single one.

## What the research says, and what Tallfred does about it

| Finding | In Tallfred |
|---|---|
| In a 6-month trial of 193 higher-risk office workers, new neck pain appeared in 17% of those prompted to take active breaks or shift posture, against 44% of controls. New low-back pain: 9% and 7%, against 33%. [Waongenngarm 2021](https://pubmed.ncbi.nlm.nih.gov/33906239/) | Break invitations, and a prompt when you've been very still for 20 minutes |
| Two minutes a day of elastic-band lateral raises cut neck and shoulder pain by about 1.4 points out of 10 over ten weeks, among 198 office workers. Twelve minutes was not significantly better. [Andersen 2011](https://research.regionh.dk/da/publications/effectiveness-of-small-daily-amounts-of-progressive-resistance-tr/) | The Daily two |
| Live visual feedback plus self-monitoring improved most targeted postures at a simulated workstation. Small study, 8 people. [Sigurdsson & Austin 2008](https://pmc.ncbi.nlm.nih.gov/articles/PMC2521871) | Tallfred mirrors you live |
| Software that prompted regular breaks helped perceived recovery from neck and arm complaints in 268 computer workers. Exercises during those breaks added nothing measurable. [van den Heuvel 2003](https://pubmed.ncbi.nlm.nih.gov/12718496/) | The break matters more than the exercise, so walking away counts |
| Longer and more static sitting, with fewer breaks, is associated with low back pain. Mostly observational. [Scoping review 2025](https://pubmed.ncbi.nlm.nih.gov/40111906/) | Sitting time is the main clock |
| Screen 50 to 100 cm away, top at or below eye level, directly ahead. [OSHA](https://www.osha.gov/etools/computer-workstations/components/monitors) | The Desk check |

These were read as abstracts and summaries, not full papers. The default times and slump thresholds are Tallfred's own choices, not research findings. Furniture heights sit in the middle of what [Omni Calculator](https://www.omnicalculator.com/health/desk-height), [CMD](https://cmd-ltd.com/advice-centre/ergonomics/choosing-desks-for-different-heights) and [Branch](https://www.branchfurniture.com/blogs/turn-key/ergonomic-desk-height-guide) suggest for the same height.

## Limits

- **Tallfred isn't medical advice,** and hasn't been tested for health outcomes. Its movements are general guidance and haven't been reviewed by a physiotherapist. Stop anything that hurts, and see someone about pain that lasts.
- One webcam can't see your spine or true depth. Tallfred infers a slump from your head and shoulders. A long look down can fool it.
- From beside the screen, head-forward and sideways slouches are hard to tell apart. Straight ahead works best.
- Windows itself spends about 2.5% of the processor running the webcam, for any app that uses it. The mode without a camera avoids that.

## Questions

**Is it a posture corrector?** It reminds and shows you; you do the correcting. Nothing to wear, nothing to buy.

**Does it help with neck and back pain at a desk?** The research above is about breaks, movement and strengthening, which Tallfred encourages. Tallfred itself hasn't been tested, so don't use it instead of care you need.

**Does it work during video calls?** It opens the webcam in shared mode so that both can use it. That worked with a stand-in for a call. Please report how it does with yours.

**Can my employer see anything?** Tallfred sends nothing to anyone. What it saves is on your PC, listed in [PRIVACY.md](PRIVACY.md).

**Mac or Linux?** Not today. The posture maths in `Tallfred.Core` is plain C#, but the camera, desktop giraffe and window are Windows only.

## Under the hood

C#, .NET 10 and WinUI 3. The desktop giraffe is a small Win32 process that never loads WinUI, and draws nothing while it stands still. The window is a second process that gives all its memory back when you close it. The 3D guides are drawn by about 900 lines of Tallfred's own code. The vision model is a 3 MB, 8-bit MoveNet that takes about 7 ms a look: [how it was made](docs/MODEL.md).

```powershell
dotnet test --project test\Tallfred.Tests
.\build.ps1
```

## Help out

Desk reports, fixes and a physiotherapist's eye are all welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). If Tallfred got you to sit up, a star helps others find it.

[MIT License](LICENSE). Fonts, model and libraries are under [their own licences](licenses/README.md).
