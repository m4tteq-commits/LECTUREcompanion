package com.lecturecompanion.core.data.repository

import com.lecturecompanion.core.data.db.NoteDao
import com.lecturecompanion.core.data.db.toDomain
import com.lecturecompanion.core.data.db.toEntity
import com.lecturecompanion.core.domain.Note
import com.lecturecompanion.core.domain.NoteKind
import com.lecturecompanion.core.domain.UuidV7
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map

class NoteRepository(private val dao: NoteDao) {

    fun observeByLecture(lectureId: String): Flow<List<Note>> =
        dao.observeByLecture(lectureId).map { rows -> rows.map { it.toDomain() } }

    suspend fun add(
        lectureId: String,
        body: String,
        timestampMs: Long?,
        kind: NoteKind = NoteKind.QUICK,
        now: Long = System.currentTimeMillis(),
    ): Note? {
        val clean = body.trim()
        if (clean.isEmpty()) return null
        val note = Note(
            id = UuidV7.generate(now),
            lectureId = lectureId,
            body = clean,
            timestampMs = timestampMs?.coerceAtLeast(0),
            kind = kind,
            createdAt = now,
            updatedAt = now,
        )
        dao.upsert(note.toEntity())
        return note
    }

    suspend fun updateBody(id: String, body: String, now: Long = System.currentTimeMillis()) {
        val existing = dao.findById(id) ?: return
        val clean = body.trim()
        if (clean.isEmpty()) return
        dao.updateBody(id, clean, now)
    }

    suspend fun delete(id: String, now: Long = System.currentTimeMillis()) {
        dao.softDelete(id, now)
    }
}
