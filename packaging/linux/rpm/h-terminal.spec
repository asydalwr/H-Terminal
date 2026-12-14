Name:           h-terminal
Version:        %{?_version}%{!?_version:2.0.0}
Release:        1%{?dist}
Summary:        A Modern Cross-Platform Terminal Emulator with Native Arabic RTL Support
License:        MIT
URL:            https://github.com/asydalwr/H-Terminal
Packager:       Hayder Fuad <hayderfuad@hterminal.local>

Requires:       fontconfig
Requires:       freetype
Requires:       libX11
Requires:       libICE
Requires:       libSM
Requires:       libicu
Requires:       zlib

%description
H-Terminal is a cross-platform GPU-accelerated terminal emulator developed by
Hayder Fuad with native POSIX PTY support, OpenType Arabic shaping via HarfBuzz,
bidirectional UAX #9 text layout, split panes, tabs, command palette, and themes.
Targets Fedora, RHEL 9, Rocky Linux 9, AlmaLinux 9, and openSUSE Leap/Tumbleweed.

%global debug_package %{nil}
%define _build_id_links none

%install
rm -rf %{buildroot}
mkdir -p %{buildroot}/opt/h-terminal \
         %{buildroot}%{_bindir} \
         %{buildroot}%{_datadir}/applications \
         %{buildroot}%{_datadir}/metainfo \
         %{buildroot}%{_datadir}/icons/hicolor/scalable/apps \
         %{buildroot}%{_datadir}/icons/hicolor/256x256/apps \
         %{buildroot}%{_mandir}/man1

cp -a %{_publish_dir}/* %{buildroot}/opt/h-terminal/
chmod 0755 %{buildroot}/opt/h-terminal/h-terminal
ln -s /opt/h-terminal/h-terminal %{buildroot}%{_bindir}/h-terminal

install -m 0644 %{_repo_root}/assets/linux/h-terminal.desktop %{buildroot}%{_datadir}/applications/h-terminal.desktop
install -m 0644 %{_repo_root}/assets/linux/io.github.hayderfuad.HTerminal.metainfo.xml %{buildroot}%{_datadir}/metainfo/
install -m 0644 %{_repo_root}/assets/branding/linux/hicolor/scalable/apps/h-terminal.svg %{buildroot}%{_datadir}/icons/hicolor/scalable/apps/h-terminal.svg
for sz in 16 24 32 48 64 128 256 512; do
  mkdir -p %{buildroot}%{_datadir}/icons/hicolor/${sz}x${sz}/apps
  install -m 0644 %{_repo_root}/assets/branding/linux/hicolor/${sz}x${sz}/apps/h-terminal.png %{buildroot}%{_datadir}/icons/hicolor/${sz}x${sz}/apps/h-terminal.png
done
install -m 0644 %{_repo_root}/packaging/linux/man/h-terminal.1 %{buildroot}%{_mandir}/man1/h-terminal.1

mkdir -p %{buildroot}%{_datadir}/licenses/%{name}
install -m 0644 %{_repo_root}/LICENSE %{_repo_root}/COPYRIGHT.md %{_repo_root}/THIRD_PARTY_NOTICES.md %{buildroot}%{_datadir}/licenses/%{name}/

%files
%license %{_datadir}/licenses/%{name}
/opt/h-terminal
%{_bindir}/h-terminal
%{_datadir}/applications/h-terminal.desktop
%{_datadir}/metainfo/io.github.hayderfuad.HTerminal.metainfo.xml
%{_datadir}/icons/hicolor/*/apps/h-terminal.*
%{_mandir}/man1/h-terminal.1*

%changelog
* Tue Dec 01 2026 Hayder Fuad <hayderfuad@hterminal.local> - 2.0.0-1
- Cross-platform Linux release with POSIX PTY, Avalonia, SkiaSharp, and HarfBuzz Arabic shaping
