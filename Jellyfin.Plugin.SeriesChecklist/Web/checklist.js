/* Series Checklist: adds "Movies in this series" to Jellyfin movie pages. */
(function () {
    'use strict';
    if (window.__seriesChecklistLoaded) return;
    window.__seriesChecklistLoaded = true;

    var SECTION_CLASS = 'seriesChecklistSection';
    var LABELS = { owned: 'Have it', digital: 'Digital only', missing: 'Need it', unreleased: 'Not out yet', partial: 'Partial' };
    var NEED = { missing: 1, digital: 1, partial: 1 };
    function badgeText(m) {
        return m.Status === 'partial' ? m.EpisodesHave + ' of ' + m.EpisodesAired + ' eps' : LABELS[m.Status];
    }
    var cache = {};

    function token() {
        try {
            if (window.ApiClient && typeof window.ApiClient.accessToken === 'function' && window.ApiClient.accessToken()) {
                return window.ApiClient.accessToken();
            }
            var creds = JSON.parse(localStorage.getItem('jellyfin_credentials') || '{}');
            var server = (creds.Servers || []).find(function (s) { return s.AccessToken; });
            return server ? server.AccessToken : null;
        } catch (e) {
            return null;
        }
    }

    function serverRoot() {
        // index.html lives at <root>/web/; the API sits at <root>/.
        var path = location.pathname.replace(/\/web\/.*$/i, '/').replace(/\/web$/i, '/');
        return location.origin + path;
    }

    function currentItemId() {
        var hash = location.hash || '';
        if (!/^#!?\/details/i.test(hash)) return null;
        var query = hash.split('?')[1] || '';
        var match = /(?:^|&)id=([0-9a-f-]{32,36})/i.exec(query);
        return match ? match[1].replace(/-/g, '').toLowerCase() : null;
    }

    function visibleDetailPage() {
        var pages = document.querySelectorAll('.itemDetailPage');
        for (var i = 0; i < pages.length; i++) {
            if (!pages[i].classList.contains('hide') && pages[i].offsetParent !== null) return pages[i];
        }
        return null;
    }

    var shopPromise = null;
    function fetchShop() {
        if (shopPromise) return shopPromise;
        var t = token();
        shopPromise = fetch(serverRoot() + 'SeriesChecklist/Shop', {
            headers: { 'Authorization': 'MediaBrowser Token="' + t + '"' }
        }).then(function (r) { return r.ok ? r.json() : { Amazon: false }; })
            .catch(function () { shopPromise = null; return { Amazon: false }; });
        return shopPromise;
    }

    var AMAZON_FORMATS = { 'DVD': 'DVD', 'Blu-ray': 'Blu-ray', '4K': '4K UHD' };
    function amazonUrl(shop, m) {
        var format = AMAZON_FORMATS[shop.AmazonFormat] || '';
        var q = (m.SearchText || (m.Title + (m.Year ? ' ' + m.Year : ''))) + (format ? ' ' + format : '');
        var url = 'https://' + shop.AmazonDomain + '/s?k=' + encodeURIComponent(q).replace(/%20/g, '+') + '&i=movies-tv';
        if (shop.AmazonTag) url += '&tag=' + encodeURIComponent(shop.AmazonTag);
        return url;
    }

    function fetchSeries(itemId) {
        if (cache[itemId]) return cache[itemId];
        var t = token();
        if (!t) return Promise.resolve(null);
        cache[itemId] = fetch(serverRoot() + 'SeriesChecklist/Item/' + itemId, {
            headers: { 'Authorization': 'MediaBrowser Token="' + t + '"' }
        }).then(function (r) {
            if (r.status === 204 || !r.ok) return null;
            return r.json();
        }).then(function (data) {
            if (!data) return null;
            return fetchShop().then(function (shop) { data.Shop = shop; return data; });
        }).catch(function () {
            delete cache[itemId];
            return null;
        });
        return cache[itemId];
    }

    function el(tag, className, text) {
        var node = document.createElement(tag);
        if (className) node.className = className;
        if (text != null) node.textContent = text;
        return node;
    }

    function injectStyles() {
        if (document.getElementById('seriesChecklistStyles')) return;
        var style = el('style');
        style.id = 'seriesChecklistStyles';
        style.textContent = [
            '.seriesChecklistSection{margin:1.5em 0 .5em}',
            '.seriesChecklistHead{display:flex;flex-wrap:wrap;align-items:baseline;gap:.4em 1em;margin-bottom:.6em}',
            '.seriesChecklistHead h2{margin:0}',
            '.seriesChecklistSummary{opacity:.75;font-size:.95em}',
            '.seriesChecklistRow{display:flex;gap:1em;overflow-x:auto;padding:.2em .1em 1em;scrollbar-width:thin}',
            '.seriesChecklistCard{flex:0 0 auto;width:8.5em;position:relative}',
            '.seriesChecklistLink{display:block;color:inherit;text-decoration:none}',
            '.seriesChecklistBuy{display:inline-block;margin-top:.35em;font-size:.78em;font-weight:600;color:#ff9900;text-decoration:none}',
            '.seriesChecklistBuy:hover{text-decoration:underline}',
            '.seriesChecklistDisclosure{opacity:.55;font-size:.75em;margin-top:-.4em}',
            '.seriesChecklistPoster{width:100%;aspect-ratio:2/3;border-radius:.3em;background:#222 center/cover no-repeat;position:relative;overflow:hidden;box-shadow:0 .1em .4em rgba(0,0,0,.4)}',
            '.seriesChecklistCard.missing .seriesChecklistPoster,.seriesChecklistCard.unreleased .seriesChecklistPoster{filter:grayscale(.85) brightness(.6)}',
            '.seriesChecklistCard.current .seriesChecklistPoster{outline:3px solid #00a4dc;outline-offset:2px}',
            '.seriesChecklistNum{position:absolute;top:.3em;left:.3em;background:rgba(0,0,0,.75);color:#fff;border-radius:1em;min-width:1.6em;padding:.05em .45em;font-size:.8em;text-align:center;font-weight:600}',
            '.seriesChecklistBadge{display:inline-block;margin-top:.4em;padding:.1em .5em;border-radius:.3em;font-size:.75em;font-weight:700;letter-spacing:.02em}',
            '.seriesChecklistBadge.owned{background:#1e7e34;color:#fff}',
            '.seriesChecklistBadge.digital{background:#2a5db0;color:#fff}',
            '.seriesChecklistBadge.missing{background:#b02a37;color:#fff}',
            '.seriesChecklistBadge.unreleased{background:#555;color:#ddd}',
            '.seriesChecklistBadge.partial{background:#b8860b;color:#fff}',
            '.seriesChecklistCard.partial .seriesChecklistPoster{filter:grayscale(.4) brightness(.8)}',
            '.seriesChecklistEpisodes{margin:-.2em 0 .7em;opacity:.8;font-size:.9em;line-height:1.5}',
            '.seriesChecklistTitle{margin-top:.3em;font-size:.9em;line-height:1.25;overflow:hidden;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical}',
            '.seriesChecklistYear{opacity:.65;font-size:.8em}',
            '.seriesChecklistRole{opacity:.65;font-size:.8em;font-style:italic;overflow:hidden;white-space:nowrap;text-overflow:ellipsis}',
            '.seriesChecklistTools{display:flex;flex-wrap:wrap;gap:.5em;margin-left:auto}',
            '.seriesChecklistTools button{background:rgba(255,255,255,.08);color:inherit;border:1px solid rgba(255,255,255,.2);border-radius:.3em;padding:.3em .7em;font:inherit;font-size:.85em;cursor:pointer}',
            '.seriesChecklistTools button[aria-pressed=true]{background:#00a4dc;border-color:#00a4dc;color:#fff}',
            '.seriesChecklistRow.onlyNeed .seriesChecklistCard:not(.missing):not(.digital):not(.partial){display:none}',
            '.seriesChecklistEmpty{opacity:.7;padding:.5em 0;display:none}',
            '.seriesChecklistRow.onlyNeed:not(:has(.missing,.digital,.partial))+.seriesChecklistEmpty{display:block}'
        ].join('\n');
        document.head.appendChild(style);
    }

    function summary(data) {
        if (data.Kind === 'tv') {
            var released = data.Movies.length - data.Unreleased;
            var tv = [data.Owned + ' of ' + released + (released === 1 ? ' season' : ' seasons') + ' complete'];
            if (data.Partial) tv.push(data.Partial + ' partial');
            if (data.Missing) tv.push(data.Missing + ' to buy');
            if (data.Unreleased) tv.push(data.Unreleased + ' not out yet');
            return tv.join(' \u00b7 ');
        }
        var bits = [data.Owned + ' of ' + (data.Movies.length - data.Unreleased) + ' on disc'];
        if (data.Digital) bits.push(data.Digital + ' digital only');
        if (data.Missing) bits.push(data.Missing + ' to buy');
        if (data.Unreleased) bits.push(data.Unreleased + ' not out yet');
        return bits.join(' · ');
    }

    function render(page, data, itemId) {
        var old = page.querySelectorAll('.' + SECTION_CLASS);
        for (var i = 0; i < old.length; i++) old[i].remove();
        if (!data || !data.Movies || data.Movies.length < (data.Kind === 'series' ? 2 : 1)) return;

        injectStyles();
        var section = el('div', 'verticalSection detailVerticalSection ' + SECTION_CLASS);
        section.setAttribute('data-item', itemId);
        var head = el('div', 'seriesChecklistHead');
        var isPerson = data.Kind === 'person';
        var isTv = data.Kind === 'tv';
        head.appendChild(el('h2', 'sectionTitle', isPerson ? 'Movies with ' + data.Name : isTv ? data.Name + ' seasons' : data.Name));
        head.appendChild(el('span', 'seriesChecklistSummary', summary(data)));
        section.appendChild(head);

        var row = el('div', 'seriesChecklistRow');
        var tools = el('div', 'seriesChecklistTools');
        var filter = el('button', null, 'Only what I need');
        filter.type = 'button';
        filter.setAttribute('aria-pressed', 'false');
        filter.addEventListener('click', function () {
            var on = row.classList.toggle('onlyNeed');
            filter.setAttribute('aria-pressed', on ? 'true' : 'false');
            row.scrollLeft = 0;
        });
        var copy = el('button', null, 'Copy need list');
        copy.type = 'button';
        copy.addEventListener('click', function () {
            var lines = [isPerson ? 'Movies with ' + data.Name : data.Name];
            data.Movies.forEach(function (m, idx) {
                if (!NEED[m.Status]) return;
                lines.push('  ' + (isPerson || isTv ? '' : '#' + (idx + 1) + ' ') + m.Title + (m.Year ? ' (' + m.Year + ')' : '')
                    + (m.Status === 'digital' ? ' [have digital]' : '')
                    + (m.Status === 'partial' ? ' [have ' + m.EpisodesHave + ' of ' + m.EpisodesAired + ' episodes]' : ''));
            });
            var text = lines.join('\n');
            var ok = function () { copy.textContent = 'Copied'; setTimeout(function () { copy.textContent = 'Copy need list'; }, 1500); };
            if (navigator.clipboard && window.isSecureContext) {
                navigator.clipboard.writeText(text).then(ok, function () { window.prompt('Copy the list:', text); });
            } else {
                window.prompt('Copy the list:', text);
            }
        });
        var all = el('a', null, 'Everything we\u2019re missing');
        all.href = missingPageUrl() + (isPerson ? '#actors' : isTv ? '#tv' : '#series');
        all.style.cssText = 'align-self:center;color:#00a4dc;font-size:.85em;text-decoration:none;margin-right:.3em';
        tools.appendChild(all);
        tools.appendChild(filter);
        tools.appendChild(copy);
        head.appendChild(tools);

        var shop = data.Shop || { Amazon: false };
        var hasBuy = false;
        if (isTv && data.MissingEpisodes && data.MissingEpisodes.length) {
            section.appendChild(el('div', 'seriesChecklistEpisodes', 'Missing from this season: ' + data.MissingEpisodes.join(', ')));
        }
        data.Movies.forEach(function (m, idx) {
            var wrapper = el('div', 'seriesChecklistCard ' + m.Status + (m.IsCurrent ? ' current' : ''));
            var card = el('a', 'seriesChecklistLink');
            wrapper.appendChild(card);
            if (m.ItemId) {
                card.href = '#/details?id=' + m.ItemId;
            } else {
                card.href = 'https://www.themoviedb.org/movie/' + m.TmdbId;
                card.target = '_blank';
                card.rel = 'noopener';
            }
            card.title = m.Title + (m.Year ? ' (' + m.Year + ')' : '') + ' \u2014 ' + badgeText(m);

            var poster = el('div', 'seriesChecklistPoster');
            var img = m.ItemId
                ? serverRoot() + 'Items/' + m.ItemId + '/Images/Primary?fillHeight=300&quality=90'
                : m.PosterUrl;
            if (img) poster.style.backgroundImage = 'url("' + img + '")';
            if (!isPerson && !isTv) poster.appendChild(el('span', 'seriesChecklistNum', String(idx + 1)));
            card.appendChild(poster);
            card.appendChild(el('span', 'seriesChecklistBadge ' + m.Status, badgeText(m)));
            card.appendChild(el('div', 'seriesChecklistTitle', m.Title));
            if (m.Year) card.appendChild(el('div', 'seriesChecklistYear', String(m.Year)));
            if (m.Character) {
                var role = el('div', 'seriesChecklistRole', m.Character);
                role.title = m.Character;
                card.appendChild(role);
            }
            if (shop.Amazon && m.Status !== 'owned') {
                var buy = el('a', 'seriesChecklistBuy', 'Amazon \u2197');
                buy.href = amazonUrl(shop, m);
                buy.target = '_blank';
                buy.rel = shop.AmazonTag ? 'noopener sponsored' : 'noopener';
                buy.title = 'Look for ' + m.Title + ' on Amazon';
                wrapper.appendChild(buy);
                hasBuy = true;
            }
            row.appendChild(wrapper);
        });
        section.appendChild(row);
        section.appendChild(el('div', 'seriesChecklistEmpty', 'Nothing to buy here.'));
        if (hasBuy && shop.AmazonTag) {
            section.appendChild(el('div', 'seriesChecklistDisclosure', 'As an Amazon Associate, the owner of this server earns from qualifying purchases.'));
        }

        var content = page.querySelector('.detailPageContent') || page;
        var anchor = content.querySelector('#castCollapsible, .peopleSection, #specialsCollapsible, .moreLikeThisSection, #similarCollapsible');
        if (anchor && anchor.parentNode) {
            anchor.parentNode.insertBefore(section, anchor);
        } else {
            content.appendChild(section);
        }
    }

    function missingPageUrl() {
        return serverRoot() + 'SeriesChecklist/MissingPage';
    }

    // A button in Jellyfin's top bar that opens the "What we're missing" page.
    var LIST_ICON = 'M14 10H2v2h12zm0-4H2v2h12zM2 16h8v-2H2zm19.5-4.5L23 13l-6.99 7-4.51-4.5L13 14l3.01 3z';
    function shown(node) {
        if (!node) return false;
        var r = node.getBoundingClientRect();
        return r.width > 0 && r.height > 0;
    }
    function addHeaderButton() {
        var existing = document.querySelectorAll('.seriesChecklistHeaderButton');
        for (var i = 0; i < existing.length; i++) if (shown(existing[i])) return;
        if (!token()) return;

        // Jellyfin 12 (React/MUI top bar): copy the Search button so it looks native.
        var searchIcon = document.querySelector('header [data-testid="SearchIcon"]');
        var search = searchIcon && searchIcon.closest('a,button');
        if (shown(search)) {
            var btn = document.createElement('a');
            btn.className = search.className + ' seriesChecklistHeaderButton';
            btn.innerHTML = search.innerHTML;
            var svg = btn.querySelector('svg');
            if (svg) {
                svg.removeAttribute('data-testid');
                svg.innerHTML = '<path d="' + LIST_ICON + '"></path>';
            }
            btn.href = missingPageUrl();
            btn.title = "What we're missing";
            btn.setAttribute('aria-label', "What we're missing");
            search.parentNode.insertBefore(btn, search);
            return;
        }

        // Older web clients.
        var right = document.querySelector('.skinHeader .headerRight');
        if (!shown(right)) return;
        var a = el('a', 'headerButton headerButtonRight paper-icon-button-light seriesChecklistHeaderButton');
        a.href = missingPageUrl();
        a.title = "What we're missing";
        a.setAttribute('aria-label', "What we're missing");
        a.style.cssText = 'display:inline-flex;align-items:center;justify-content:center;color:inherit';
        a.innerHTML = '<svg viewBox="0 0 24 24" width="24" height="24" fill="currentColor" aria-hidden="true"><path d="' + LIST_ICON + '"></path></svg>';
        var legacySearch = right.querySelector('.headerSearchButton');
        right.insertBefore(a, legacySearch || right.firstChild);
    }

    var inflight = null;
    function check() {
        addHeaderButton();
        var itemId = currentItemId();
        if (!itemId || inflight === itemId) return;
        var page = visibleDetailPage();
        if (!page) return;
        var existing = page.querySelector('.' + SECTION_CLASS);
        if (existing && existing.getAttribute('data-item') === itemId) return;
        inflight = itemId;
        fetchSeries(itemId).then(function (data) {
            inflight = null;
            if (currentItemId() !== itemId) return;
            var p = visibleDetailPage();
            var stale = p && p.querySelector('.' + SECTION_CLASS);
            if (p && (data || stale)) render(p, data, itemId);
        });
    }

    var timer = null;
    function schedule() {
        if (timer) return;
        timer = setTimeout(function () { timer = null; check(); }, 250);
    }

    window.addEventListener('hashchange', schedule);
    document.addEventListener('viewshow', schedule, true);
    new MutationObserver(schedule).observe(document.body, { childList: true, subtree: true });
    schedule();
})();
