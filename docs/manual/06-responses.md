# Responses

## Views

The response body can be shown prettified (highlighted) or as raw text. Responses larger than the limit in
[Settings](09-settings.md) are shown as raw text to stay responsive. `Ctrl+F` searches the body.

XML that has a DOCTYPE is not prettified. It is shown as it was sent, and Hermes does not open the entities or
external files it names. The same applies to Beautify on an XML request body, which leaves the text unchanged.

Image responses open in Preview. An image of more than 50 million pixels shows "Image too large to preview" instead;
save it to a file to view it.

## Large responses

Hermes reads a response up to the **Max response size** in [Settings](09-settings.md), 100 MB by default. The limit
counts the size after decompression, so a small compressed response that expands to a huge one stops there too.

A response over the limit keeps the part that was read and shows a **Truncated** tag in its header. The size next to
it reads "100 MB of 250 MB" when the server gave the full size of an uncompressed response, and "first 100 MB" when
it didn't. Copy and **Save response to file** give you only the part that was read; the suggested file name is then
`response-truncated`. To get all of it, raise the limit and send the request again.

A higher limit uses more memory: showing a text response takes several times its size.

## Collapsing the response

The chevron at the start of the response header collapses the response, so the request editor gets the room. With
the response below the request it becomes a bar at the bottom of the tab, which still shows the status, time and size
of the last response. With the response beside the request it becomes a narrow strip at the right edge, which shows a
status dot (hover it for the full status) and the status code and time written downwards.

Click the bar or strip, press `Ctrl+J` or double-click the line between request and response to expand it again;
dragging that line to the bottom (or to the right edge) also collapses it. Switching layout keeps the response
collapsed. The response expands by itself when a new one arrives or a send fails. Each tab remembers whether its
response is collapsed and where the line was in each layout, also after a restart.

## The exact sent request

Each response shows the request as it was sent, after variables were resolved: the request line, one row per header
and the body. Credentials (headers set by auth, `Authorization`, `Proxy-Authorization`, `Cookie` and `X-Api-Key`) show
as dots. The eye reveals a value and the copy button copies the real one, also while it is masked. Values stay on one
line; the expand button shows a long one in full. The same buttons are on the header lists of a request. See
[Secrets](secrets.md).

## Saved responses

The last responses of a saved request are kept in the data folder, in `responses/`. See
[Data folder](08-data-folder.md).

The saved copy has cookie values, credential headers and your secrets masked, so it can differ from what you saw right
after sending. Everything else is saved as received, including tokens that Hermes doesn't know are secrets. See
[Secrets](secrets.md#responses-are-otherwise-saved-as-received).

To keep responses out of the data folder, turn on **Don't save responses** in the request's Settings (save the request to
keep the switch), or turn off **Save responses with requests** in [Settings](09-settings.md) for all requests. Responses
saved before stay, and reopening the request shows the newest of those.

## Cookies

Hermes keeps cookies between requests. Open the cookies from the status bar. **Clear all cookies** in
[Settings](09-settings.md) removes them.

## Timing

The response shows the time the request took.
