package dev.ordex

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import androidx.datastore.preferences.preferencesDataStore
import androidx.room.*
import kotlinx.coroutines.flow.Flow
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

val Context.settings by preferencesDataStore("ui")
@Entity data class Pc(@PrimaryKey val pin:String,val name:String,val ip:String,val mac:String,val credential:String,val last:Long)
@Entity data class Recent(@PrimaryKey val id:String,val pc:String,val path:String,val label:String,val date:Long,val favorite:Boolean)
@Dao interface Records {
    @Query("SELECT * FROM Pc ORDER BY last DESC") fun all():Flow<List<Pc>>
    @Insert(onConflict=OnConflictStrategy.REPLACE) suspend fun save(pc:Pc)
    @Delete suspend fun remove(pc:Pc)
    @Query("SELECT * FROM Recent ORDER BY date DESC") fun recent():Flow<List<Recent>>
    @Insert(onConflict=OnConflictStrategy.REPLACE) suspend fun remember(item:Recent)
    @Delete suspend fun forget(item:Recent)
}
@Database(entities=[Pc::class,Recent::class],version=1,exportSchema=false)
abstract class OrdexDb:RoomDatabase(){abstract fun records():Records}
object Vault {
    private const val alias="ordex.paired.v1"
    @Synchronized private fun key():SecretKey {
        val ks=KeyStore.getInstance("AndroidKeyStore").apply {load(null)}
        (ks.getKey(alias,null) as? SecretKey)?.let{return it}
        return KeyGenerator.getInstance("AES","AndroidKeyStore").apply{
            init(KeyGenParameterSpec.Builder(alias,KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build())
        }.generateKey()
    }
    fun seal(value:String,pin:String):String {
        val cipher=Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE,key())
        cipher.updateAAD(pin.toByteArray())
        return Base64.encodeToString(cipher.iv+cipher.doFinal(value.toByteArray()),Base64.NO_WRAP)
    }
    fun open(pc:Pc):String{
        val raw=Base64.decode(pc.credential,Base64.NO_WRAP)
        val cipher=Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.DECRYPT_MODE,key(),GCMParameterSpec(128,raw,0,12))
        cipher.updateAAD(pc.pin.toByteArray())
        return cipher.doFinal(raw,12,raw.size-12).decodeToString()
    }
}
