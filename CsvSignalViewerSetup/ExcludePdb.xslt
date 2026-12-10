<?xml version="1.0" encoding="utf-8"?>
<!--
  heat.exe 目录收集后的 XSLT 过滤：删除 Source 以 .pdb 结尾的整个 Component，
  即调试符号不进 MSI。由 CsvSignalViewerSetup.wixproj 的 HarvestDirectory/Transforms 引用。

  heat 5.x 生成的 File 元素通常不含 Name，文件名在 Source="SourceDir\xxx.pdb" 里，故按 Source 结尾匹配。
-->
<xsl:stylesheet version="1.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:wix="http://wixtoolset.org/schemas/v4/wxs">
  <xsl:output method="xml" indent="yes" />

  <xsl:template match="@*|node()">
    <xsl:copy>
      <xsl:apply-templates select="@*|node()" />
    </xsl:copy>
  </xsl:template>

  <xsl:template match="wix:Component[wix:File/@Source[substring(., string-length(.) - 3) = '.pdb'] or wix:File/@Name[substring(., string-length(.) - 3) = '.pdb']]" />
</xsl:stylesheet>
