Yes to all your proposed answers:
1. All standard HTML entities, named and numeric, so "Tom &amp; Jerry S01E01" becomes "Tom & Jerry S01E01" and "It&#39;s" becomes "It's".
2. Every indexer that uses RssParser.GetTitle, so one shared rule covers all of them.
3. Decode one level only, so "&amp;amp;" becomes "&amp;". A title with no encoded values stays unchanged.
