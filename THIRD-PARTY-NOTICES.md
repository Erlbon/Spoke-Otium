# Third-party notices

Spoke-Otium contains no code of other projects. It starts one program of its own:

## ares

A multi-system emulator, https://github.com/ares-emulator/ares, under the ISC licence, with BSD notices for some of its
parts (see ares's own `LICENSE` and its `thirdparty` folder). Spoke-Otium starts it as a separate program and does not
ship it. When ares is shipped beside Spoke-Otium, its licence and notices go with it.

Spoke-Otium uses facts read from ares v148's source to talk to it: the consoles' names, their file types, the names and
checksums of their system files, the order of ares's keyboard keys, the paths in its settings file and the words of its
error messages. Each is named in the code where it is used.
