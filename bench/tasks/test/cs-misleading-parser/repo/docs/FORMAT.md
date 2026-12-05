# Line files

The network is described by the files `data/lines/*.line`, one or more lines per file, exported from the timetable
system.

```
# comment up to the end of the line
operator "Bernmobil"
mode tram

line 6 "Fischermätteli – Worb Dorf"
  stop Bern, Fischermätteli (Kante A) [0]
  stop Bern (Weissenbühl) [3]
  stop Worb, Dorf
end
```

- `operator "…"` and `mode bus|tram|train` apply to all following lines of the file.
- `line <id> "<name>"` starts a line; the id is a number or a word such as `S3` or `N11`. Line ids are unique in
  the whole network.
- `stop <name> [minute]` adds a stop. The name runs to the end of the line, to `[` or to `#`. The optional minute
  is the time from the first stop.
- `end` closes the line. A line has at least two stops.

## Stop names

The network compares stops by their normalized name:

- Leading and trailing spaces are removed and several spaces count as one.
- A platform suffix at the end of the name, `(Kante <x>)`, `(Gleis <x>)` or `(Steig <x>)`, only names the
  platform and is dropped: `Thun, Bahnhof (Gleis 2)` and `Thun, Bahnhof (Gleis 3)` are the same stop
  `Thun, Bahnhof`.
- Other parentheses are part of the name: `Bern (Kirchenfeld)` and `Bern (Weissenbühl)` are two different stops.
- The abbreviation `Bhf` stands for `Bahnhof`.
