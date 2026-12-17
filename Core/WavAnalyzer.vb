Imports System.IO

' WAV(PCM整数/浮動小数点、WAVE_FORMAT_EXTENSIBLE含む)の自前解析。
' ffmpegが無くてもWAVだけは診断できるようにするための経路。
Public Module WavAnalyzer
    Public Function IsWavFile(path As String) As Boolean
        Return String.Equals(IO.Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(IO.Path.GetExtension(path), ".wave", StringComparison.OrdinalIgnoreCase)
    End Function

    Public Function AnalyzeWav(path As String) As TrackStats
        Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
            Using br As New BinaryReader(fs)
                Dim riff = ReadFourCc(br)
                If riff <> "RIFF" AndAlso riff <> "RIFX" Then
                    Throw New InvalidDataException("WAV形式ではありません(RIFFヘッダーがありません)。")
                End If
                br.ReadUInt32() ' RIFFサイズ
                If ReadFourCc(br) <> "WAVE" Then
                    Throw New InvalidDataException("WAV形式ではありません(WAVEヘッダーがありません)。")
                End If

                Dim audioFormat = 0
                Dim channels = 0
                Dim sampleRate = 0
                Dim bitsPerSample = 0
                Dim track As TrackStats = Nothing

                While fs.Position + 8 <= fs.Length
                    Dim chunkId = ReadFourCc(br)
                    Dim chunkSize = br.ReadUInt32()
                    Dim chunkStart = fs.Position
                    If chunkId = "fmt " Then
                        audioFormat = br.ReadUInt16()
                        channels = br.ReadUInt16()
                        sampleRate = CInt(br.ReadUInt32())
                        br.ReadUInt32() ' byteRate
                        br.ReadUInt16() ' blockAlign
                        bitsPerSample = br.ReadUInt16()
                        If audioFormat = &HFFFE AndAlso chunkSize >= 40 Then
                            ' WAVE_FORMAT_EXTENSIBLE: SubFormat GUIDの先頭2バイトが実形式
                            fs.Position = chunkStart + 24
                            audioFormat = br.ReadUInt16()
                        End If
                    ElseIf chunkId = "data" Then
                        If channels <= 0 OrElse sampleRate <= 0 OrElse bitsPerSample <= 0 Then
                            Throw New InvalidDataException("WAVのfmt情報が読めませんでした。")
                        End If
                        track = New TrackStats With {.StreamIndex = 0, .Codec = CodecName(audioFormat, bitsPerSample)}
                        Dim acc As New SampleAccumulator(channels, sampleRate)
                        Dim dataBytes As Long = If(chunkSize = &HFFFFFFFFUI, fs.Length - chunkStart, chunkSize)
                        ReadData(br, acc, audioFormat, channels, bitsPerSample, dataBytes)
                        acc.FillTrack(track)
                        Return track
                    End If
                    ' 次チャンクへ(奇数サイズは1バイトパディング)
                    fs.Position = chunkStart + chunkSize + (chunkSize Mod 2)
                End While
                Throw New InvalidDataException("WAVのdataチャンクが見つかりませんでした。")
            End Using
        End Using
    End Function

    Private Function CodecName(audioFormat As Integer, bits As Integer) As String
        If audioFormat = 3 Then Return "pcm_f" & bits.ToString() & "le"
        Return "pcm_s" & bits.ToString() & "le"
    End Function

    Private Function ReadFourCc(br As BinaryReader) As String
        Dim bytes = br.ReadBytes(4)
        If bytes.Length < 4 Then Throw New InvalidDataException("ファイルが途中で終わっています。")
        Return Text.Encoding.ASCII.GetString(bytes)
    End Function

    Private Sub ReadData(br As BinaryReader, acc As SampleAccumulator, audioFormat As Integer,
                         channels As Integer, bitsPerSample As Integer, dataBytes As Long)
        Dim bytesPerSample = Math.Max(1, bitsPerSample \ 8)
        Dim frameBytes = bytesPerSample * channels
        Dim blockFrames = 16384
        Dim buffer(blockFrames * frameBytes - 1) As Byte
        Dim values(blockFrames * channels - 1) As Double
        Dim remaining = dataBytes
        While remaining > 0
            Dim want = CInt(Math.Min(CLng(buffer.Length), remaining))
            want -= want Mod frameBytes
            If want <= 0 Then Exit While
            Dim got = br.BaseStream.Read(buffer, 0, want)
            If got <= 0 Then Exit While
            got -= got Mod frameBytes
            Dim samples = got \ bytesPerSample
            For s = 0 To samples - 1
                values(s) = DecodeSample(buffer, s * bytesPerSample, audioFormat, bitsPerSample)
            Next
            acc.AddInterleaved(values, samples)
            remaining -= got
        End While
    End Sub

    Private Function DecodeSample(buffer As Byte(), offset As Integer, audioFormat As Integer, bits As Integer) As Double
        If audioFormat = 3 Then
            If bits = 32 Then Return BitConverter.ToSingle(buffer, offset)
            If bits = 64 Then Return BitConverter.ToDouble(buffer, offset)
            Throw New InvalidDataException("未対応の浮動小数点WAVです(" & bits.ToString() & "bit)。")
        End If
        Select Case bits
            Case 8
                Return (buffer(offset) - 128) / 128.0
            Case 16
                Return BitConverter.ToInt16(buffer, offset) / 32768.0
            Case 24
                Dim v As Integer = buffer(offset) Or (CInt(buffer(offset + 1)) << 8) Or (CInt(buffer(offset + 2)) << 16)
                If v >= &H800000 Then v -= &H1000000
                Return v / 8388608.0
            Case 32
                Return BitConverter.ToInt32(buffer, offset) / 2147483648.0
            Case Else
                Throw New InvalidDataException("未対応のWAVビット深度です(" & bits.ToString() & "bit)。")
        End Select
    End Function
End Module
