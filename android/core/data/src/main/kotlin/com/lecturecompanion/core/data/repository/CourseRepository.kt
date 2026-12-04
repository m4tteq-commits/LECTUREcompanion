package com.lecturecompanion.core.data.repository

import com.lecturecompanion.core.data.db.CourseDao
import com.lecturecompanion.core.data.db.toDomain
import com.lecturecompanion.core.data.db.toEntity
import com.lecturecompanion.core.domain.Course
import com.lecturecompanion.core.domain.UuidV7
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map

class CourseRepository(private val dao: CourseDao) {

    fun observeAll(): Flow<List<Course>> = dao.observeAll().map { rows -> rows.map { it.toDomain() } }

    suspend fun find(id: String): Course? = dao.findById(id)?.toDomain()

    suspend fun create(
        title: String,
        code: String? = null,
        professor: String? = null,
        semester: String? = null,
        colorArgb: Long? = null,
        now: Long = System.currentTimeMillis(),
    ): Course {
        val cleanTitle = title.trim()
        require(cleanTitle.isNotEmpty()) { "Course title must not be empty" }
        val course = Course(
            id = UuidV7.generate(now),
            title = cleanTitle,
            code = code?.trim()?.takeIf { it.isNotEmpty() },
            professor = professor?.trim()?.takeIf { it.isNotEmpty() },
            semester = semester?.trim()?.takeIf { it.isNotEmpty() },
            colorArgb = colorArgb,
            createdAt = now,
            updatedAt = now,
        )
        dao.upsert(course.toEntity())
        return course
    }

    suspend fun update(
        id: String,
        title: String,
        code: String?,
        professor: String?,
        semester: String?,
        colorArgb: Long?,
        now: Long = System.currentTimeMillis(),
    ): Course? {
        val existing = dao.findById(id) ?: return null
        val cleanTitle = title.trim()
        require(cleanTitle.isNotEmpty()) { "Course title must not be empty" }
        dao.update(
            id = id,
            title = cleanTitle,
            code = code?.trim()?.takeIf { it.isNotEmpty() },
            professor = professor?.trim()?.takeIf { it.isNotEmpty() },
            semester = semester?.trim()?.takeIf { it.isNotEmpty() },
            colorArgb = colorArgb,
            now = now,
        )
        return dao.findAnyById(id)?.toDomain()
    }

    /**
     * Soft-deletes the course. Lectures are detached first so the user's audio
     * and notes are never removed as a side effect of deleting a subject.
     */
    suspend fun delete(id: String, now: Long = System.currentTimeMillis()) {
        dao.detachLectures(id, now)
        dao.softDelete(id, now)
    }
}
