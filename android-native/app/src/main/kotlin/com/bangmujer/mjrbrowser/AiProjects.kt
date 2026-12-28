package com.bangmujer.mjrbrowser

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.util.UUID

data class AiProject(val id: String, val name: String)

/** Separate metadata file; deleting a project never deletes chat contents. */
class AiProjects(context: Context) {
    private val file = java.io.File(context.filesDir, "mjr_ai_projects.json")
    val projects = mutableListOf<AiProject>()
    private val assignments = mutableMapOf<String, String>()
    init {
        runCatching {
            val root = JSONObject(file.readText())
            val array = root.optJSONArray("projects") ?: JSONArray()
            for (i in 0 until array.length()) {
                val o = array.getJSONObject(i)
                val id = o.getString("id")
                if (id.isNotBlank()) projects.add(AiProject(id, o.getString("name")))
            }
            val map = root.optJSONObject("sessionProject") ?: JSONObject()
            for (id in map.keys()) {
                val pid = map.optString(id)
                if (projects.any { it.id == pid }) assignments[id] = pid
            }
        }
    }
    private fun save() {
        val array = JSONArray()
        projects.forEach { array.put(JSONObject().put("id", it.id).put("name", it.name)) }
        val map = JSONObject()
        assignments.forEach { (key, value) -> map.put(key, value) }
        val atomic = android.util.AtomicFile(file)
        val output = atomic.startWrite()
        try {
            output.write(JSONObject().put("projects", array).put("sessionProject", map).toString().toByteArray(Charsets.UTF_8))
            atomic.finishWrite(output)
        } catch (e: Exception) {
            atomic.failWrite(output)
            throw e
        }
    }
    fun create(name: String): AiProject {
        val p = AiProject(UUID.randomUUID().toString(), name.trim().ifBlank { "Proyek baru" })
        projects.add(p); save(); return p
    }
    fun rename(id: String, name: String) {
        val i = projects.indexOfFirst { it.id == id }
        if (i >= 0 && name.isNotBlank()) { projects[i] = projects[i].copy(name = name.trim()); save() }
    }
    fun delete(id: String) {
        projects.removeAll { it.id == id }; assignments.entries.removeAll { it.value == id }; save()
    }
    fun projectFor(sessionId: String): String? = assignments[sessionId]
    fun move(sessionId: String, id: String?) {
        if (id == null || projects.none { it.id == id }) assignments.remove(sessionId) else assignments[sessionId] = id
        save()
    }
}
