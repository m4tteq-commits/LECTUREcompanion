package com.lecturecompanion.core.data.db

import androidx.room.Dao
import androidx.room.Entity
import androidx.room.Index
import androidx.room.PrimaryKey
import androidx.room.Query
import androidx.room.Upsert
import kotlinx.coroutines.flow.Flow

@Entity(tableName = "study_material_sync", indices = [Index("lectureId")])
data class StudyMaterialEntity(
    @PrimaryKey val id: String,
    val lectureId: String?,
    val kind: String?,
    val title: String?,
    val createdAt: Long,
    val sha256: String?,
    val sizeBytes: Long,
    val rev: Long,
    val deleted: Boolean,
    val ready: Boolean,
)

@Dao
interface StudyMaterialDao {
    @Query("SELECT * FROM study_material_sync WHERE lectureId = :lectureId AND deleted = 0 ORDER BY createdAt DESC, id")
    fun observe(lectureId: String): Flow<List<StudyMaterialEntity>>

    @Query("SELECT * FROM study_material_sync WHERE id = :id")
    suspend fun find(id: String): StudyMaterialEntity?

    @Query("SELECT * FROM study_material_sync WHERE deleted = 0 AND ready = 0 ORDER BY createdAt, id")
    suspend fun pending(): List<StudyMaterialEntity>

    @Query("SELECT COUNT(*) FROM study_material_sync WHERE deleted = 0 AND ready = 0")
    fun observePendingCount(): Flow<Int>

    @Query("UPDATE study_material_sync SET ready = 1 WHERE id = :id AND rev = :rev AND deleted = 0")
    suspend fun setReady(id: String, rev: Long)

    @Upsert
    suspend fun upsert(material: StudyMaterialEntity)
}
