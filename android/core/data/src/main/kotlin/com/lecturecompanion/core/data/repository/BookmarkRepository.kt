package com.lecturecompanion.core.data.repository

import com.lecturecompanion.core.data.db.BookmarkDao
import com.lecturecompanion.core.data.db.toDomain
import com.lecturecompanion.core.data.db.toEntity
import com.lecturecompanion.core.domain.Bookmark
import com.lecturecompanion.core.domain.BookmarkType
import com.lecturecompanion.core.domain.UuidV7
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map

class BookmarkRepository(private val dao: BookmarkDao) {

    fun observeByLecture(lectureId: String): Flow<List<Bookmark>> =
        dao.observeByLecture(lectureId).map { rows -> rows.map { it.toDomain() } }

    suspend fun add(
        lectureId: String,
        type: BookmarkType,
        timestampMs: Long,
        label: String? = null,
        now: Long = System.currentTimeMillis(),
    ): Bookmark {
        val bookmark = Bookmark(
            id = UuidV7.generate(now),
            lectureId = lectureId,
            label = label?.trim()?.takeIf { it.isNotEmpty() } ?: type.name,
            type = type,
            timestampMs = timestampMs.coerceAtLeast(0),
            createdAt = now,
            updatedAt = now,
        )
        dao.upsert(bookmark.toEntity())
        return bookmark
    }

    suspend fun delete(id: String, now: Long = System.currentTimeMillis()) {
        dao.softDelete(id, now)
    }
}
