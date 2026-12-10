# Feed format

The market feed is published as assets of the [`feed` release](https://github.com/b99h/goldsmith-market/releases/tag/feed):

```
https://github.com/b99h/goldsmith-market/releases/download/feed/index.json
https://github.com/b99h/goldsmith-market/releases/download/feed/<region>-<house>.tsv.gz
```

The feed builder runs about every 30 minutes and uploads only the houses that changed. `index.json` is always uploaded last, so it never points at a file that isn't up yet. Please don't poll more often than that.

All prices are in copper. All times are Unix seconds (UTC).

## index.json

```json
{"format":1,"generated":1796166300,"houses":[
{"region":"us","id":111,"name":"Alliance Normal","file":"us-111.tsv.gz","t":1796166000,"listings":48210,"items":9120}
]}
```

| Field | Meaning |
| --- | --- |
| `format` | Feed format version (currently `1`) |
| `generated` | When this index was written |
| `houses[].region` | Blizzard region: `us`, `eu`, `kr` or `tw` |
| `houses[].id` | Auction house ID |
| `houses[].name` | House name, e.g. `Horde Hardcore` |
| `houses[].file` | The house's file name in the same release |
| `houses[].t` | Time of Blizzard's snapshot the file was built from |
| `houses[].listings` | Listings in that snapshot |
| `houses[].items` | Item rows in the file |

## House files

Each `<region>-<house>.tsv.gz` file is gzip-compressed UTF-8 text with `\n` line endings. It starts with header lines:

```
#goldsmith-feed 1
#t=1796166000
#house=Alliance Normal
#fields=min,med,qty,auctions,m3,m7,m14,m30,soldPerDay,days,avgQty
```

Every other line is tab-separated, and its first field gives the type. Readers should skip types they don't know.

### `i`: item rows

```
i	<key>	<min>,<med>,<qty>,<auctions>,<m3>,<m7>,<m14>,<m30>,<soldPerDay>,<days>,<avgQty>
```

`key` is an item ID. For gear sold with bonus IDs (suffixes and the like), the key is the item ID, a colon, then the sorted bonus IDs joined by dots, e.g. `12345:1700.6654`. Every variant is also counted under its plain item ID.

| Field | Meaning |
| --- | --- |
| `min` | Lowest unit price listed now (0 if none listed) |
| `med` | Median unit price now, weighted by quantity |
| `qty` | Total quantity listed now |
| `auctions` | Number of listings now |
| `m3`, `m7`, `m14`, `m30` | Median of the daily medians over the last 3, 7, 14 and 30 days, today included |
| `soldPerDay` | Estimated units sold per day over the last 7 days. Empty until there are 3 hours of comparable snapshots |
| `days` | Days with price data, up to 31 |
| `avgQty` | Average quantity listed over the last 7 days |

Sales are estimated by comparing consecutive snapshots. A listing that disappears with time still left counts as sold, as does the reduced part of a commodity listing. Cancelled listings look the same, so treat `soldPerDay` as an estimate.

### `h`: daily history

```
h	<itemId>	<14 comma-separated daily medians, oldest first>
```

These rows hold the last 14 days, ending today, with `0` for a day without data. They appear for plain items with at least two days of data.

### `s`: suffix trends

```
s	<bonus>	<14 comma-separated entries, oldest first>
```

`bonus` is the bonus part of a variant key (e.g. `6654` or `1700.6654`). Each day's entry is `ratio:qty` or empty:

- `ratio` is the median, across items, of the variant's price divided by the plain item's price, in thousandths (1250 means 25% more).
- `qty` is the total listed with that bonus that day.

## Compatibility

Additions that older readers can safely skip, such as new line types, keep format `1`. A change that would make old readers misread the data raises the format number. Current helpers refuse files with a newer format.
