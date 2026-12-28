# Calculator

A scientific calculator for Android that writes maths the way you do on paper, and answers the same
way: with real fractions, roots and π instead of a row of decimals.

<p align="center">
  <img src="docs/img/exact.png" width="24%" alt="sin(π/3) + 1/√2, answered as (√2 + √3)/2">
  <img src="docs/img/derivative.png" width="24%" alt="The derivative of X² sin(X), answered as 2X sin(X) + X² cos(X)">
  <img src="docs/img/integral.png" width="24%" alt="The antiderivative of X² ln(X), answered as X³ ln(X)/3 − X³/9">
  <img src="docs/img/sum.png" width="24%" alt="The sum of 1/X for X from 1 to 10, answered as 7381/2520">
</p>

## What it can do

- **Exact results.** `0.1 + 0.2` is 3/10, `√12` is 2√3 and `cos(15°)` is (√2+√6)/4. One key switches
  between that and decimals.
- **Derivatives and integrals as formulas.** Leave the boxes for the point or the bounds empty and you
  get the formula. Fill them in and you get the number.
- **Sums and products** (Σ and Π), permutations and combinations, factorials, logarithms to any base,
  roots of any degree, trigonometric and hyperbolic functions, in radians or degrees.
- **The result as you type**, before you press `=`.
- **Editing like in a text field.** Tap anywhere in the formula to put the cursor there, or go back to
  earlier calculations and change them.
- **Nothing gets lost.** The formula, the last result and the history are still there when you come back,
  even if Android has closed the app in the meantime.

Some numbers that calculators like to get wrong, or refuse:

| You type | You get |
|---|---|
| `1 − cos(10⁻⁶)` in radians | 5×10⁻¹³ |
| `200!` | 7.886578674×10³⁷⁴ |
| `e¹⁰⁰⁰` | 1.970071114×10⁴³⁴ |
| `log₄(8)` | 3/2 |

## Good to know

| To do this | press |
|---|---|
| Use the yellow label above a key | `SHIFT`, then the key |
| Use the red label (sinh, cosh, tanh) | `hyp`, then the key |
| Switch between exact and decimal | `S⇔D` |
| Switch between radians and degrees | `RAD` / `DEG` |
| Type the variable X | `SHIFT` `π` |
| Get out of a fraction, root or exponent | `▶` |
| Go through earlier calculations | `SHIFT` `◀` and `SHIFT` `▶` |
| Copy the result | hold your finger on it |

What it cannot do: complex numbers, solving equations and plotting. There is no ∞ key either, but a
large bound such as 10⁶ usually does the job. Not every function has an antiderivative that can be
written down, and the calculator does not find all that exist; it then says `Math ERROR`. With bounds,
such an integral still works.

## Install

### ➜ [Download the APK](https://github.com/Rain92/calculator-app/releases/latest)

Open the downloaded file on your phone. Android asks once whether your browser may install apps; that is
normal for anything that does not come from the Play Store. The app needs Android 7 or newer on a 64-bit
ARM phone, which is practically every phone since 2019.

It has no internet access, no ads and no accounts. The only permission it asks for is to vibrate when you
press a key.

### Build it yourself

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download), the Android SDK and a JDK (21 works,
27 is too new).

```sh
git clone https://github.com/Rain92/calculator-app && cd calculator-app
dotnet workload install maui-android      # with sudo if .NET is installed system-wide

export ANDROID_HOME=/path/to/Android/Sdk JAVA_HOME=/path/to/jdk-21
dotnet publish Calculator/Calculator.csproj -c Release -f net11.0-android
```

Connect the phone with USB debugging switched on, and install it:

```sh
adb install -r Calculator/bin/Release/net11.0-android/publish/com.rain92.calculator-Signed.apk
```

An app you build yourself is signed with your own key. To switch between it and the download, uninstall
the other one first.

## How it calculates

Numbers stay exact for as long as possible: as fractions of whole numbers of any size, combined with
square roots and powers of π. Only when there is no such form, as for `sin(1)`, the calculator goes on
with 34 significant digits, of which it shows 10 to 15. Integrals with bounds are the exception. They
are worked out numerically with about 15 digits, and digits that look uncertain are left out.

Very narrow peaks in a wide integral can be missed, as with any calculator that samples the function.

## The code

| Folder | |
|---|---|
| `Calculator.Core` | All of the maths: parsing, exact numbers, derivatives, integrals and the layout of formulas. Does not depend on any user interface. |
| `Calculator` | The Android app, made with .NET MAUI |
| `Calculator.Tests` | About a thousand tests: `dotnet test Calculator.Tests/Calculator.Tests.csproj` |

## Licence

[GPL-3.0](LICENSE). The font is [Open Sans](https://fonts.google.com/specimen/Open+Sans), which has a
licence of its own.
