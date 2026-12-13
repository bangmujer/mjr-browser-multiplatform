package com.bangmujer.mjrbrowser

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Tes Batch C: paging menu (pola iOS 1.2.68) + persistensi tab + tab tidak aktif. */
class BatchCTest {

    @Test
    fun menuPagerExactlyOnePage() {
        val pages = MenuPager.pages((1..20).toList())
        assertEquals(1, pages.size)
        assertEquals(20, pages[0].size)
    }

    @Test
    fun menuPagerLastPageBorrowsFromPrevious() {
        // 23 item: 20 + 3 → pinjam 1, jadi 19 + 4.
        val pages = MenuPager.pages((1..23).toList())
        assertEquals(2, pages.size)
        assertEquals(19, pages[0].size)
        assertEquals(4, pages[1].size)
        assertEquals(listOf(20, 21, 22, 23), pages[1])
        assertEquals((1..19).toList(), pages[0])
    }

    @Test
    fun menuPagerLastPageOfFourDoesNotBorrow() {
        val pages = MenuPager.pages((1..24).toList())
        assertEquals(2, pages.size)
        assertEquals(20, pages[0].size)
        assertEquals(4, pages[1].size)
    }

    @Test
    fun menuPagerEmptyAndDots() {
        assertTrue(MenuPager.pages(emptyList<Int>()).isEmpty())
        assertEquals("● ○ ○", MenuPager.dots(0, 3))
        assertEquals("○ ●", MenuPager.dots(1, 2))
    }

    @Test
    fun tabStoreSerializeDropsIncognitoAndBlankUrls() {
        val now = 1_700_000_000_000L
        val json = TabStore.serialize(
            listOf(
                SavedTabRecord("1", "Biasa", "https://contoh.com", null, now),
                SavedTabRecord("2", "Rahasia", "https://rahasia.contoh", null, now, isIncognito = true),
                SavedTabRecord("3", "Awal", "", null, now)
            ),
            "1"
        )
        assertFalse(json.contains("rahasia.contoh"))
        assertFalse(json.contains("Rahasia"))
        assertTrue(json.contains("contoh.com"))
        val parsed = TabStore.parse(json)
        assertEquals(1, parsed.tabs.size)
        assertEquals("1", parsed.activeTabId)
        assertEquals("https://contoh.com", parsed.tabs[0].url)
    }

    @Test
    fun tabStoreParseRoundTripKeepsGroupAndTimestamp() {
        val now = 1_700_000_000_000L
        val session = TabStore.parse(
            TabStore.serialize(
                listOf(SavedTabRecord("9", "Judul", "https://a.com/x", "grup-1", now)),
                "9"
            )
        )
        assertEquals(1, session.tabs.size)
        assertEquals("grup-1", session.tabs[0].groupId)
        assertEquals(now, session.tabs[0].lastUsedAt)
        assertEquals("9", session.activeTabId)
    }

    @Test
    fun tabStoreParseCorruptAndLegacyArrayAreSafe() {
        assertTrue(TabStore.parse("bukan json {{").tabs.isEmpty())
        assertTrue(TabStore.parse("").tabs.isEmpty())
        val legacy = TabStore.parse("""[{"id":"5","title":"L","url":"https://b.com","lastUsedAt":42}]""")
        assertEquals(1, legacy.tabs.size)
        assertEquals("https://b.com", legacy.tabs[0].url)
    }

    @Test
    fun inactiveThresholdIs21DaysAndExcludesActiveTab() {
        val now = 1_800_000_000_000L
        val old = now - TabStore.INACTIVE_AFTER_MS - 1000L
        val fresh = now - TabStore.INACTIVE_AFTER_MS + 1000L
        assertTrue(TabStore.isInactive(old, isActive = false, now = now))
        assertFalse(TabStore.isInactive(fresh, isActive = false, now = now))
        assertFalse(TabStore.isInactive(old, isActive = true, now = now))
        assertEquals(21L, TabStore.daysAgo(old + 1000L, now))
    }
}
