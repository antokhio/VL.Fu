set windows-shell := ["powershell.exe", "-NoLogo", "-NoProfile", "-Command"]

[private]
mod _pack '.just/pack.just'

# Build Release, run tests, and pack VL.Fu into artifacts/ (defaults to current HEAD tag, or 0.0.0)
pack version="": (_pack::all version)
