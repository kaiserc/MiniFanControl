#!/usr/bin/env python3
"""Generate self-hosted flat SVG badges for GitHub Stars and Total Release Downloads."""

import html
import json
import os
import sys
import urllib.request

W_MAP = {
    'i': 3.5, 'l': 3.5, 'I': 4.5, '|': 4.5, '.': 4.0, ' ': 4.0, '-': 4.5, '/': 5.0,
    'f': 4.2, 't': 4.5, 'r': 4.8, 'j': 4.0, '1': 6.8, ',': 4.0, '+': 7.2,
    'm': 10.2, 'w': 9.2, 'M': 9.8, 'W': 10.6, 'O': 8.4, 'Q': 8.4, 'G': 8.2, 'D': 8.2,
    'H': 8.0, 'N': 8.0, 'R': 7.6, 'S': 7.4, 'A': 7.4, 'B': 7.4, 'C': 7.4, 'E': 6.8,
    'F': 6.4, 'K': 7.4, 'L': 6.2, 'P': 6.8, 'T': 6.8, 'U': 7.8, 'V': 7.4, 'X': 7.4,
    'Y': 6.8, 'Z': 7.2,
}

STAR_ICON = (
    '<g transform="translate(5,3.5) scale(0.82)" fill="#fff">'
    '<path d="M8 .25a.75.75 0 0 1 .673.418l1.882 3.815 4.21.612a.75.75 0 0 1 '
    '.416 1.279l-3.046 2.97.719 4.192a.751.751 0 0 1-1.088.791L8 12.347l-3.766 '
    '1.98a.75.75 0 0 1-1.088-.79l.72-4.194L.818 6.374a.75.75 0 0 1 .416-1.28l4.21-.611L7.327.668A.75.75 0 0 1 8 .25Z"/>'
    '</g>'
)

DOWNLOAD_ICON = (
    '<g transform="translate(5,3.5) scale(0.82)" fill="#fff">'
    '<path d="M2.75 14A1.75 1.75 0 0 1 1 12.25v-2.5a.75.75 0 0 1 1.5 0v2.5c0 .138.112.25.25.25h10.5a.25.25 '
    '0 0 0 .25-.25v-2.5a.75.75 0 0 1 1.5 0v2.5A1.75 1.75 0 0 1 13.25 14Z"/>'
    '<path d="M7.25 7.689V2a.75.75 0 0 1 1.5 0v5.689l1.97-1.969a.749.749 0 1 1 1.06 1.06l-3.25 '
    '3.25a.749.749 0 0 1-1.06 0L4.22 6.78a.749.749 0 1 1 1.06-1.06l1.97 1.969Z"/>'
    '</g>'
)


def text_w(s):
    total = 0.0
    for ch in s:
        if ch in W_MAP:
            total += W_MAP[ch]
        elif ch.isupper():
            total += 7.6
        elif ch.isdigit():
            total += 6.8
        else:
            total += 6.4
    return int(round(total))


def format_count(n):
    if n >= 1000000:
        return f"{n / 1000000:.1f}M".rstrip('0').rstrip('.')
    if n >= 10000:
        return f"{n / 1000:.1f}k".rstrip('0').rstrip('.')
    return f"{n:,}"


def render_badge(left, right, color, icon_svg=''):
    icon_pad = 16 if icon_svg else 0
    lw = text_w(left) + 12 + icon_pad
    rw = max(24, text_w(right) + 12)
    tw = lw + rw
    lx = int(round(((lw - icon_pad) / 2.0 + icon_pad) * 10))
    rx = int(round((lw + rw / 2.0) * 10))
    l_esc = html.escape(left)
    r_esc = html.escape(right)
    return (
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{tw}" height="20" viewBox="0 0 {tw} 20" '
        f'role="img" aria-label="{l_esc}: {r_esc}">\n'
        f'  <title>{l_esc}: {r_esc}</title>\n'
        f'  <linearGradient id="s" x2="0" y2="100%">\n'
        f'    <stop offset="0" stop-color="#bbb" stop-opacity=".1"/>\n'
        f'    <stop offset="1" stop-opacity=".1"/>\n'
        f'  </linearGradient>\n'
        f'  <clipPath id="r">\n'
        f'    <rect width="{tw}" height="20" rx="3" fill="#fff"/>\n'
        f'  </clipPath>\n'
        f'  <g clip-path="url(#r)">\n'
        f'    <rect width="{lw}" height="20" fill="#555"/>\n'
        f'    <rect x="{lw}" width="{rw}" height="20" fill="{color}"/>\n'
        f'    <rect width="{tw}" height="20" fill="url(#s)"/>\n'
        f'  </g>\n'
        f'  {icon_svg}\n'
        f'  <g fill="#fff" text-anchor="middle" font-family="Verdana,Geneva,DejaVu Sans,sans-serif" '
        f'text-rendering="geometricPrecision" font-size="110">\n'
        f'    <text aria-hidden="true" x="{lx}" y="150" fill="#010101" fill-opacity=".3" transform="scale(.1)">{l_esc}</text>\n'
        f'    <text x="{lx}" y="140" transform="scale(.1)" fill="#fff">{l_esc}</text>\n'
        f'    <text aria-hidden="true" x="{rx}" y="150" fill="#010101" fill-opacity=".3" transform="scale(.1)">{r_esc}</text>\n'
        f'    <text x="{rx}" y="140" transform="scale(.1)" fill="#fff">{r_esc}</text>\n'
        f'  </g>\n'
        f'</svg>\n'
    )


def fetch_json(url, token):
    headers = {'User-Agent': 'MiniFanControl-Badge-Updater', 'Accept': 'application/vnd.github+json'}
    if token:
        headers['Authorization'] = f'Bearer {token}'
    req = urllib.request.Request(url, headers=headers)
    with urllib.request.urlopen(req, timeout=15) as r:
        return json.loads(r.read().decode('utf-8'))


def fetch_stats(repo, token):
    repo_data = fetch_json(f'https://api.github.com/repos/{repo}', token)
    stars = int(repo_data.get('stargazers_count', 0))

    total_downloads = 0
    page = 1
    while True:
        releases = fetch_json(
            f'https://api.github.com/repos/{repo}/releases?per_page=100&page={page}', token
        )
        if not releases:
            break
        for rel in releases:
            for asset in rel.get('assets', []):
                total_downloads += int(asset.get('download_count', 0))
        if len(releases) < 100:
            break
        page += 1
    return stars, total_downloads


def main():
    repo = os.environ.get('GITHUB_REPOSITORY', 'kaiserc/MiniFanControl')
    token = os.environ.get('GITHUB_TOKEN', '')
    out_dir = sys.argv[1] if len(sys.argv) > 1 else '.'

    if '--stars' in sys.argv and '--downloads' in sys.argv:
        stars = int(sys.argv[sys.argv.index('--stars') + 1])
        downloads = int(sys.argv[sys.argv.index('--downloads') + 1])
    else:
        stars, downloads = fetch_stats(repo, token)

    os.makedirs(out_dir, exist_ok=True)
    stars_svg = render_badge('Stars', format_count(stars), '#ca8a04', STAR_ICON)
    dl_svg = render_badge('Downloads', format_count(downloads), '#2563eb', DOWNLOAD_ICON)

    with open(os.path.join(out_dir, 'stars.svg'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(stars_svg)
    with open(os.path.join(out_dir, 'downloads.svg'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(dl_svg)

    print(f'Generated badges in {out_dir}: Stars={stars}, Downloads={downloads}')


if __name__ == '__main__':
    main()
